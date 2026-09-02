using Microsoft.Extensions.DependencyInjection;
using RPGCharacterManager.Core.Abstractions.Engine;
using RPGCharacterManager.Engine;

namespace RPGCharacterManager.Tests.Engine;

public sealed class SystemRandomSourceTests
{
    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Next_SingleValue_ReturnsThatValue(int value)
    {
        Assert.Equal(value, new SystemRandomSource().Next(value, value));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 3)]
    [InlineData(1, 4)]
    [InlineData(1, 6)]
    [InlineData(1, 8)]
    [InlineData(1, 10)]
    [InlineData(1, 12)]
    [InlineData(1, 20)]
    [InlineData(1, 100)]
    [InlineData(1, 777)]
    [InlineData(1, 1000000)]
    [InlineData(-20, -1)]
    [InlineData(-20, 20)]
    [InlineData(int.MinValue, int.MaxValue - 1)]
    [InlineData(int.MinValue + 1, int.MaxValue)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void Next_SupportedRange_NeverLeavesInclusiveBounds(int minimum, int maximum)
    {
        var source = new SystemRandomSource();
        for (var index = 0; index < 2048; index++)
        {
            Assert.InRange(source.Next(minimum, maximum), minimum, maximum);
        }
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(-1, 0)]
    [InlineData(int.MinValue, int.MinValue + 1)]
    [InlineData(int.MaxValue - 1, int.MaxValue)]
    public void Next_TwoValues_BothEndpointsAreReachable(int minimum, int maximum)
    {
        var source = new SystemRandomSource();
        var values = Enumerable.Range(0, 512).Select(_ => source.Next(minimum, maximum)).ToHashSet();

        // Smoke test границ, не проверка точных частот: вероятность случайно
        // не увидеть одну из двух граней за 512 бросков равна 2^(-511).
        Assert.Equal(2, values.Count);
        Assert.Contains(minimum, values);
        Assert.Contains(maximum, values);
    }

    [Fact]
    public void Next_ReversedBounds_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SystemRandomSource().Next(2, 1));
    }

    [Fact]
    public void Next_ConcurrentCalls_StayInBounds()
    {
        var source = new SystemRandomSource();
        Parallel.For(0, 10000, _ => Assert.InRange(source.Next(1, 20), 1, 20));
    }

    [Fact]
    public void Registration_UsesSystemRandomSourceForFormulaEngine()
    {
        using var services = new ServiceCollection().AddFormulaEngine().BuildServiceProvider();
        Assert.IsType<SystemRandomSource>(services.GetRequiredService<IRandomSource>());
        var engine = services.GetRequiredService<IFormulaEngine>();
        foreach (var expression in new[] { "1d20", "Кубик(1; 20)", "Случайное(1; 20)" })
        {
            var result = engine.Evaluate(expression);
            Assert.True(result.IsSuccess, result.Error);
            Assert.InRange(result.Value.AsNumber(), 1, 20);
        }
    }
}
