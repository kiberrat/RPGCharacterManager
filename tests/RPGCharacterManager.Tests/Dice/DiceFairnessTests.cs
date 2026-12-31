using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Core.Abstractions.Engine;
using RPGCharacterManager.Core.Models.Dice;
using RPGCharacterManager.Dice;
using RPGCharacterManager.Engine;
using RPGCharacterManager.Engine.Functions;
using Xunit.Abstractions;

namespace RPGCharacterManager.Tests.Dice;

/// <summary>
/// Проверка честности кубиков на большой выборке.
///
/// Броски идут тем же путём, что и в приложении: выражение, движок формул,
/// записывающий источник, генератор операционной системы. Порог отклонения взят
/// с запасом: у честного кубика он превышается примерно раз на миллиард запусков,
/// поэтому упавший тест означает настоящую ошибку, а не невезение.
/// </summary>
public sealed class DiceFairnessTests(ITestOutputHelper output)
{
    private const int RollCount = 1_000_000;
    private const int DicePerExpression = 1000;
    private const double DeviationLimit = 6;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(100)]
    public void StandardDie_EveryFaceIsEquallyLikely(int sides)
    {
        var counts = new long[sides];

        foreach (var value in Roll(sides, RollCount))
        {
            counts[value - 1]++;
        }

        var average = counts.Select((count, index) => (double)count * (index + 1)).Sum() / RollCount;
        var deviation = Deviation(counts);

        output.WriteLine(
            $"d{sides}: среднее {average:F4} (ожидается {(sides + 1) / 2.0:F1}), " +
            $"реже всего {counts.Min()}, чаще всего {counts.Max()}, " +
            $"ожидается {RollCount / (double)sides:F0}, отклонение {deviation:F2}");

        Assert.True(deviation < DeviationLimit, $"d{sides} неравномерен: отклонение {deviation:F2}");
    }

    [Fact]
    public void ConsecutiveRolls_DoNotDependOnEachOther()
    {
        const int Sides = 20;
        var pairs = new long[Sides * Sides];
        var previous = 0;

        foreach (var value in Roll(Sides, RollCount + 1))
        {
            if (previous > 0)
            {
                pairs[((previous - 1) * Sides) + value - 1]++;
            }

            previous = value;
        }

        var deviation = Deviation(pairs);
        output.WriteLine($"Пары соседних бросков d20: отклонение {deviation:F2}");

        Assert.True(deviation < DeviationLimit, $"Соседние броски связаны: отклонение {deviation:F2}");
    }

    [Fact]
    public void StandardDice_AreAllCovered() =>
        Assert.Equal([2, 3, 4, 6, 8, 10, 12, 20, 100], StandardDice.Sides);

    private static IEnumerable<int> Roll(int sides, int count)
    {
        var source = new SystemRandomSource();
        var engine = new FormulaEngine([new DiceFunction(source)], source);

        for (var remaining = count; remaining > 0; remaining -= DicePerExpression)
        {
            var recorder = new RecordingRandomSource(source);
            var dice = Math.Min(remaining, DicePerExpression);
            var result = engine.Evaluate($"{dice}d{sides}", null, recorder);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(dice, recorder.Casts.Count);
            Assert.Equal(recorder.Casts.Sum(cast => cast.Value), result.Value.AsNumber());

            foreach (var cast in recorder.Casts)
            {
                yield return cast.Value;
            }
        }
    }

    /// <summary>
    /// Критерий хи-квадрат, приведённый преобразованием Уилсона — Хилферти
    /// к числу стандартных отклонений.
    /// </summary>
    private static double Deviation(long[] counts)
    {
        var expected = counts.Sum() / (double)counts.Length;
        var chiSquare = counts.Sum(count => (count - expected) * (count - expected) / expected);
        var spread = 2.0 / (9.0 * (counts.Length - 1));

        return (Math.Cbrt(chiSquare / (counts.Length - 1)) - (1 - spread)) / Math.Sqrt(spread);
    }
}
