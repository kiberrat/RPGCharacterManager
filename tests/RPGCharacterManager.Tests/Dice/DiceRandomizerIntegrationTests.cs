using Microsoft.Extensions.Logging.Abstractions;
using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.Dice;
using RPGCharacterManager.Engine;

namespace RPGCharacterManager.Tests.Dice;

public sealed class DiceRandomizerIntegrationTests
{
    [Theory]
    [InlineData(RollMode.Normal, 1)]
    [InlineData(RollMode.Advantage, 2)]
    [InlineData(RollMode.Disadvantage, 2)]
    public async Task CryptoRoll_RecordedAndRestoredWithoutChangingDice(RollMode mode, int attemptCount)
    {
        await using var context = await DiceTestContext.CreateAsync(100, 1);
        var service = new DiceService(
            context.Characters.ContextFactory,
            context.Characters.Builder,
            context.Characters.Formulas,
            new SystemRandomSource(),
            new FixedSettingsService(new AppSettings()),
            NullLogger<DiceService>.Instance);

        var result = await service.RollAsync(new RollRequest("4d20 + 3", mode));
        Assert.True(result.IsSuccess, result.Error);
        var outcome = result.Value;
        Assert.Equal(attemptCount, outcome.Attempts.Count);
        foreach (var attempt in outcome.Attempts)
        {
            Assert.Equal(4, attempt.Dice.Count);
            Assert.All(attempt.Dice, die =>
            {
                Assert.Equal(20, die.Sides);
                Assert.InRange(die.Value, 1, 20);
            });
            Assert.Equal(attempt.Dice.Sum(die => die.Value) + 3, attempt.Total);
        }

        var expected = mode == RollMode.Disadvantage
            ? outcome.Attempts.Min(attempt => attempt.Total)
            : outcome.Attempts.Max(attempt => attempt.Total);
        Assert.Equal(expected, outcome.Total);
        Assert.Equal(expected, Assert.Single(outcome.Attempts, attempt => attempt.IsChosen).Total);

        var history = await service.GetHistoryAsync(null, 100);
        Assert.True(history.IsSuccess, history.Error);
        var restored = Assert.Single(history.Value);
        Assert.Equal(outcome.Id, restored.Id);
        Assert.Equal(outcome.Total, restored.Total);
        for (var index = 0; index < attemptCount; index++)
        {
            Assert.Equal(outcome.Attempts[index].Dice, restored.Attempts[index].Dice);
            Assert.Equal(outcome.Attempts[index].IsChosen, restored.Attempts[index].IsChosen);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(20)]
    public async Task RepeatedResults_AreNotRerolledOrCompensated(int value)
    {
        await using var context = await DiceTestContext.CreateAsync(100, value);
        for (var index = 0; index < 10; index++)
        {
            var result = await context.Service.RollAsync(new RollRequest("1d20"));
            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(value, Assert.Single(result.Value.Dice).Value);
            Assert.Equal(value, result.Value.Total);
        }
        Assert.Equal(10, context.Random.Count);
    }
}
