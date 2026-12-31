using System.Globalization;
using System.Numerics;
using RPGCharacterManager.Core.Abstractions.Dice;

namespace RPGCharacterManager.UI.DiceScene;

/// <summary>Положение кубика в один момент броска.</summary>
/// <param name="Position">Центр: X вправо, Y вверх от стола, Z к зрителю.</param>
/// <param name="Rotation">Поворот.</param>
public readonly record struct DiePose(Vector3 Position, Quaternion Rotation);

/// <summary>
/// Рассчитанный бросок: путь каждого кубика от руки до полной остановки.
///
/// Что выпало, решила служба бросков ещё до расчёта. Физика честно определяет,
/// какой гранью кубик ляжет, а выпавшее число ставится именно на эту грань.
/// </summary>
public sealed class DiceThrow
{
    /// <summary>Наибольшее число кубиков на столе: больше уже не разглядеть.</summary>
    public const int MaximumShown = 60;

    /// <summary>Сколько секунд камера приближается к улёгшимся кубикам.</summary>
    public const double FocusTime = 0.35;

    /// <summary>Дольше кубики не катятся: затянувшийся бросок показывается быстрее.</summary>
    public const double LongestRoll = 3.2;

    private DiceThrow(IReadOnlyList<ThrownDie> dice, float halfWidth, float halfDepth, double restTime, int hidden)
    {
        Dice = dice;
        HalfWidth = halfWidth;
        HalfDepth = halfDepth;
        RestTime = restTime;
        Hidden = hidden;
    }

    /// <summary>Кубики на столе.</summary>
    public IReadOnlyList<ThrownDie> Dice { get; }

    /// <summary>Половина ширины стола.</summary>
    public float HalfWidth { get; }

    /// <summary>Половина глубины стола.</summary>
    public float HalfDepth { get; }

    /// <summary>Время, к которому все кубики остановились, в секундах.</summary>
    public double RestTime { get; }

    /// <summary>Число кубиков, не поместившихся на стол.</summary>
    public int Hidden { get; }

    /// <summary>Полная длительность показа.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(RestTime + FocusTime);

    /// <summary>Рассчитывает бросок.</summary>
    /// <param name="casts">Выпавшие кубики.</param>
    /// <param name="seed">Зерно полёта. На результат оно не влияет.</param>
    /// <returns>Готовый к показу бросок.</returns>
    public static DiceThrow Create(IReadOnlyList<DieCast> casts, int seed)
    {
        var shown = casts.Take(MaximumShown).ToArray();
        var solids = shown.Select(cast => DieSolid.For(cast.Sides)).ToArray();
        var run = DiceSimulation.RunBest(solids, seed);
        var speed = Math.Max(1, run.RestTime / LongestRoll);

        return new DiceThrow(
            [.. shown.Select((cast, index) => new ThrownDie(solids[index], cast.Value, run.Paths[index], speed))],
            run.HalfWidth,
            run.HalfDepth,
            run.RestTime / speed,
            casts.Count - shown.Length);
    }
}

/// <summary>
/// Один брошенный кубик: его путь и числа на гранях.
/// </summary>
public sealed class ThrownDie
{
    private readonly DiePose[] _path;
    private readonly double _speed;
    private readonly Quaternion _turn;
    private readonly int[] _values;
    private readonly bool _isTextFlipped;

    internal ThrownDie(DieSolid solid, int value, DiePose[] path, double speed)
    {
        Solid = solid;
        Value = value;
        _path = path;
        _speed = speed;
        _turn = Quaternion.Identity;
        _values = [.. solid.Mesh.Faces.Select(face => face.Value)];

        var rest = path[^1].Rotation;
        var landed = DiceSimulation.LandedFace(solid, rest);
        var source = solid.Mesh.FindFaceIndex(value);

        ResultFace = landed;

        if (source < 0)
        {
            _values[landed] = value;
            return;
        }

        var best = float.NegativeInfinity;

        foreach (var turn in solid.SymmetriesBetween(source, landed))
        {
            // Из равноправных поворотов берётся тот, при котором число ближе к прямому.
            var spot = solid.Spots.First(candidate => candidate.ValueFace == source);
            var up = -Vector3.Transform(spot.Up, rest * turn).Z;

            if (up > best)
            {
                best = up;
                _turn = turn;
            }
        }

        if (float.IsNegativeInfinity(best))
        {
            // Грани шара неравноправны: числа меняются местами.
            (_values[source], _values[landed]) = (_values[landed], value);
            return;
        }

        ResultFace = source;
        _isTextFlipped = best < 0 && !solid.ReadsFromBelow;
    }

    /// <summary>Тело.</summary>
    public DieSolid Solid { get; }

    /// <summary>Выпавшее число.</summary>
    public int Value { get; }

    /// <summary>Грань с выпавшим числом.</summary>
    public int ResultFace { get; }

    /// <summary>Сколько кадров занимает рассчитанный путь.</summary>
    public int Frames => _path.Length;

    /// <summary>Возвращает число грани; ноль — грань пустая.</summary>
    /// <param name="face">Номер грани.</param>
    /// <returns>Число.</returns>
    public int ValueOf(int face) => _values[face];

    /// <summary>Возвращает верх числа с учётом его поворота на грани.</summary>
    /// <param name="spot">Место числа.</param>
    /// <returns>Направление вверх в осях тела.</returns>
    public Vector3 UpOf(LabelSpot spot) => _isTextFlipped ? -spot.Up : spot.Up;

    /// <summary>
    /// Возвращает надпись грани. Числа вроде 6 и 9 отмечены точкой:
    /// на лежащем кубике их иначе не различить.
    /// </summary>
    /// <param name="value">Число.</param>
    /// <returns>Надпись.</returns>
    public string TextOf(int value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);

        if (text.AsSpan().IndexOfAny('6', '9') < 0 || text.AsSpan().IndexOfAnyExcept("01689") >= 0 || text[^1] == '0')
        {
            return text;
        }

        var turned = string.Concat(text.Reverse().Select(digit => digit switch { '6' => '9', '9' => '6', _ => digit }));

        return turned != text && int.Parse(turned, CultureInfo.InvariantCulture) <= Solid.Mesh.Sides ? text + "." : text;
    }

    /// <summary>Возвращает положение кубика.</summary>
    /// <param name="time">Время с начала броска в секундах.</param>
    /// <returns>Положение и поворот вместе с расстановкой чисел.</returns>
    public DiePose PoseAt(double time)
    {
        var frame = Math.Clamp(time * _speed * DiceSimulation.FramesPerSecond, 0, _path.Length - 1);
        var index = Math.Min((int)frame, _path.Length - 1);
        var next = Math.Min(index + 1, _path.Length - 1);
        var part = (float)(frame - index);

        return new DiePose(
            Vector3.Lerp(_path[index].Position, _path[next].Position, part),
            Quaternion.Slerp(_path[index].Rotation, _path[next].Rotation, part) * _turn);
    }
}
