using System.Numerics;
using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.UI.DiceScene;
using Xunit.Abstractions;

namespace RPGCharacterManager.Tests.Dice;

/// <summary>
/// Проверка физики броска: кубик показывает выпавшее число и ложится как настоящий.
/// </summary>
public sealed class DiceThrowTests(ITestOutputHelper output)
{
    private const int Throws = 30;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(14)]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(777)]
    public void Кубик_ЛожитсяРовно_ИПоказываетВыпавшееЧисло(int sides)
    {
        var slow = 0;
        var total = 0.0;

        for (var seed = 0; seed < Throws; seed++)
        {
            var value = 1 + (seed * 37 % sides);
            var result = DiceThrow.Create([new DieCast(sides, value)], seed);
            var die = Assert.Single(result.Dice);

            AssertLanded(result, die);
            Assert.Equal(value, die.ValueOf(die.ResultFace));
            AssertNoJump(die, result);

            total += result.RestTime;
            slow += result.RestTime > 2.9 ? 1 : 0;
        }

        output.WriteLine($"d{sides}: в среднем {total / Throws:0.00} с, долгих {slow}");
        Assert.True(slow <= 1, $"d{sides}: слишком долгих бросков {slow}");
    }

    [Fact]
    public void КаждоеЧислоКаждогоКубика_ОказываетсяНаВыпавшейГрани()
    {
        foreach (var sides in new[] { 2, 3, 4, 6, 7, 8, 10, 12, 20, 100 })
        {
            for (var value = 1; value <= sides; value++)
            {
                var die = DiceThrow.Create([new DieCast(sides, value)], value).Dice[0];
                Assert.Equal(value, die.ValueOf(die.ResultFace));
                Assert.True(Alignment(die, double.MaxValue) > 0.999, $"d{sides}: {value} не на своей грани");
            }
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(60)]
    public void ГорстьРазныхКубиков_НеПроваливаетсяДругВДруга(int count)
    {
        int[] kinds = [4, 6, 8, 10, 12, 20, 2, 3, 100];
        DieCast[] casts = [.. Enumerable.Range(0, count).Select(index => new DieCast(kinds[index % kinds.Length], 1 + (index % 2)))];

        for (var seed = 0; seed < 4; seed++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var result = DiceThrow.Create(casts, seed);
            output.WriteLine($"{count} шт.: расчёт {clock.ElapsedMilliseconds} мс, полёт {result.RestTime:0.00} с, кадров {result.Dice[0].Frames}");

            Assert.All(result.Dice, die => AssertLanded(result, die));

            foreach (var (first, index) in result.Dice.Select((die, index) => (die, index)))
            {
                foreach (var second in result.Dice.Skip(index + 1))
                {
                    Assert.True(Depth(first, second) < 0.12f, $"кубики перекрылись на {Depth(first, second):0.00}");
                }
            }
        }
    }

    [Fact]
    public void ГорстьИкосаэдров_НеЗаставляетЖдать()
    {
        for (var seed = 0; seed < 4; seed++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var result = DiceThrow.Create([.. Enumerable.Repeat(new DieCast(20, 7), 60)], seed);
            output.WriteLine($"60 шт. d20: расчёт {clock.ElapsedMilliseconds} мс, полёт {result.RestTime:0.00} с, кадров {result.Dice[0].Frames}");

            Assert.True(result.RestTime <= DiceThrow.LongestRoll + 0.01, $"полёт {result.RestTime:0.00} с, кадров {result.Dice[0].Frames}");
            Assert.All(result.Dice, die => AssertLanded(result, die));
        }
    }

    [Fact]
    public void ОгромнаяГорсть_ПоказываетСколькоПоместилось()
    {
        var result = DiceThrow.Create([.. Enumerable.Repeat(new DieCast(6, 3), 1000)], 1);

        Assert.Equal(DiceThrow.MaximumShown, result.Dice.Count);
        Assert.Equal(1000 - DiceThrow.MaximumShown, result.Hidden);
    }

    [Fact]
    public void УКаждойФормыСвояФизика()
    {
        var materials = new[] { 2, 3, 4, 6, 8, 10, 12, 20, 100 }.Select(sides => DieSolid.For(sides).Material).ToArray();
        Assert.Equal(materials.Length, materials.Distinct().Count());

        // У куба инерция одинакова по всем осям, а монету вокруг ребра крутить легче, чем вокруг оси.
        var cube = DieSolid.For(6).Inertia;
        var coin = DieSolid.For(2).Inertia;
        Assert.Equal(cube.X, cube.Z, 0.001f);
        Assert.True(coin.Z > coin.X * 1.4f);
    }

    [Theory]
    [InlineData(6, 6, "6")]
    [InlineData(10, 6, "6.")]
    [InlineData(10, 9, "9.")]
    [InlineData(20, 16, "16")]
    [InlineData(20, 8, "8")]
    [InlineData(100, 68, "68.")]
    [InlineData(100, 69, "69")]
    public void ШестёркаИДевятка_ОтмеченыТочкой(int sides, int value, string expected) =>
        Assert.Equal(expected, DiceThrow.Create([new DieCast(sides, value)], 1).Dice[0].TextOf(value));

    private static void AssertLanded(DiceThrow result, ThrownDie die)
    {
        var pose = die.PoseAt(double.MaxValue);
        Assert.True(Alignment(die, double.MaxValue) > 0.999, $"d{die.Solid.Mesh.Sides} лежит неровно");

        var lowest = die.Solid.Vertices.Min(vertex => World(die, pose, vertex).Y);
        Assert.InRange(lowest, -0.02f, 0.03f);
        Assert.InRange(pose.Position.X, -result.HalfWidth, result.HalfWidth);
        Assert.InRange(pose.Position.Z, -result.HalfDepth, result.HalfDepth);
    }

    // Между соседними кадрами кубик не должен перескакивать: это выдало бы подкрутку.
    private static void AssertNoJump(ThrownDie die, DiceThrow result)
    {
        for (var time = Math.Max(0, result.RestTime - 0.2); time < result.RestTime; time += 1.0 / 60)
        {
            var turn = Quaternion.Dot(die.PoseAt(time).Rotation, die.PoseAt(time + (1.0 / 60)).Rotation);
            var degrees = 2 * Math.Acos(Math.Min(1, Math.Abs(turn))) * 180 / Math.PI;
            Assert.True(degrees < 10, $"d{die.Solid.Mesh.Sides}: рывок {degrees:0}° перед остановкой");
        }
    }

    private static float Alignment(ThrownDie die, double time)
    {
        var normal = Vector3.Transform(die.Solid.Mesh.Faces[die.ResultFace].Normal, die.PoseAt(time).Rotation);
        return die.Solid.ReadsFromBelow ? -normal.Y : normal.Y;
    }

    private static Vector3 World(ThrownDie die, DiePose pose, Vector3 point) =>
        pose.Position + Vector3.Transform(point * die.Solid.Material.Size, pose.Rotation);

    private static float Depth(ThrownDie first, ThrownDie second)
    {
        var (from, to) = (first.PoseAt(double.MaxValue), second.PoseAt(double.MaxValue));
        var back = Quaternion.Conjugate(to.Rotation);

        return first.Solid.Vertices.Max(vertex =>
        {
            var local = Vector3.Transform(World(first, from, vertex) - to.Position, back) / second.Solid.Material.Size;
            return -second.Solid.Planes.Max(plane => Plane.DotCoordinate(plane, local));
        });
    }
}
