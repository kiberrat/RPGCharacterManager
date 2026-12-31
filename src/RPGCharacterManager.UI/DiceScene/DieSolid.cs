using System.Collections.Concurrent;
using System.Numerics;
using RPGCharacterManager.Core.Models.Dice;

namespace RPGCharacterManager.UI.DiceScene;

/// <summary>
/// Место числа на теле кубика.
/// </summary>
/// <param name="Face">Грань, на которой написано число.</param>
/// <param name="ValueFace">Грань, которой принадлежит значение.</param>
/// <param name="Position">Середина числа.</param>
/// <param name="Up">Верх числа в плоскости грани.</param>
/// <param name="Height">Высота цифр.</param>
public readonly record struct LabelSpot(int Face, int ValueFace, Vector3 Position, Vector3 Up, float Height);

/// <summary>
/// Тело кубика, подготовленное к расчёту: точки касания, плоскости граней,
/// объём, инерция и места чисел. Размер единичный, центр масс в начале координат.
/// </summary>
public sealed class DieSolid
{
    private const float Tolerance = 0.002f;

    private static readonly ConcurrentDictionary<int, DieSolid> Cache = new();

    private DieSolid(DieMesh mesh)
    {
        Mesh = mesh;
        Material = DieMaterial.For(mesh.Shape);
        IsBall = mesh.Shape == DieShape.Ball;

        // У тетраэдра и нечётного бочонка сверху не грань, а вершина или ребро:
        // выпавшей считается нижняя грань, а её число написано у верхнего угла.
        ReadsFromBelow = mesh.Shape == DieShape.Tetrahedron
            || (mesh.Shape == DieShape.Barrel && mesh.Sides % 2 != 0);

        Vertices = Distinct(mesh.Faces.SelectMany(face => face.Vertices));
        Planes = [.. mesh.Faces.Select(face => new Plane(face.Normal, -Vector3.Dot(face.Normal, face.Vertices[0])))];

        var middles = mesh.Faces.SelectMany(face => face.Vertices.Select(
            (vertex, index) => (vertex + face.Vertices[(index + 1) % face.Vertices.Count]) / 2));

        // Рёбра представлены серединами: без них кубики проходили бы друг в друга ребро в ребро.
        Probes = IsBall ? [] : [.. Vertices, .. Distinct(middles)];
        Feet = IsBall ? [] : [.. Vertices, .. Bulges(mesh)];
        Spots = IsBall ? [] : [.. CreateSpots(mesh, ReadsFromBelow)];

        (Volume, Inertia) = Measure(mesh);
    }

    /// <summary>Форма.</summary>
    public DieMesh Mesh { get; }

    /// <summary>Физические свойства.</summary>
    public DieMaterial Material { get; }

    /// <summary>Тело рассчитывается как шар.</summary>
    public bool IsBall { get; }

    /// <summary>Результат определяет нижняя грань, а не верхняя.</summary>
    public bool ReadsFromBelow { get; }

    /// <summary>Вершины без повторов.</summary>
    public Vector3[] Vertices { get; }

    /// <summary>Плоскости граней.</summary>
    public Plane[] Planes { get; }

    /// <summary>Точки, которыми тело касается других кубиков.</summary>
    public Vector3[] Probes { get; }

    /// <summary>Точки, которыми тело касается стола и бортиков.</summary>
    public Vector3[] Feet { get; }

    /// <summary>Места чисел. У шара числа ставятся по граням во время рисования.</summary>
    public LabelSpot[] Spots { get; }

    /// <summary>Объём тела.</summary>
    public float Volume { get; }

    /// <summary>Моменты инерции на единицу плотности вокруг собственных осей.</summary>
    public Vector3 Inertia { get; }

    /// <summary>Возвращает тело кубика с указанным числом граней.</summary>
    /// <param name="sides">Число граней.</param>
    /// <returns>Подготовленное тело.</returns>
    public static DieSolid For(int sides) =>
        Cache.GetOrAdd(Math.Max(sides, DieMesh.MinimumSides), static count => new DieSolid(DieMesh.Create(count)));

    /// <summary>
    /// Находит повороты, переводящие тело в себя, а одну его грань — в другую.
    ///
    /// Благодаря им выпавшее число оказывается на той грани, которой кубик лёг сам:
    /// тело повёрнуто ещё до броска, и подкручивать его в конце не приходится.
    /// </summary>
    /// <param name="from">Грань с выпавшим числом.</param>
    /// <param name="to">Грань, которой кубик лёг.</param>
    /// <returns>Подходящие повороты; у шара их может не быть.</returns>
    public IEnumerable<Quaternion> SymmetriesBetween(int from, int to)
    {
        var source = Mesh.Faces[from];
        var target = Mesh.Faces[to];

        if (IsBall || source.Vertices.Count != target.Vertices.Count)
        {
            yield break;
        }

        var start = Basis(source.Normal, source.Vertices[0] - source.Center);

        foreach (var vertex in target.Vertices)
        {
            var turn = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(
                Matrix4x4.Transpose(start) * Basis(target.Normal, vertex - target.Center)));

            if (Vertices.All(point => Contains(Vector3.Transform(point, turn))))
            {
                yield return turn;
            }
        }
    }

    private bool Contains(Vector3 point) =>
        Vertices.Any(vertex => Vector3.DistanceSquared(vertex, point) < Tolerance * Tolerance * 4);

    private static Matrix4x4 Basis(Vector3 normal, Vector3 direction)
    {
        var side = Vector3.Normalize(direction - (normal * Vector3.Dot(direction, normal)));
        var third = Vector3.Cross(normal, side);

        return new Matrix4x4(
            side.X, side.Y, side.Z, 0,
            third.X, third.Y, third.Z, 0,
            normal.X, normal.Y, normal.Z, 0,
            0, 0, 0, 1);
    }

    private static Vector3[] Distinct(IEnumerable<Vector3> points)
    {
        var found = new List<Vector3>();

        foreach (var point in points)
        {
            if (!found.Exists(known => Vector3.DistanceSquared(known, point) < Tolerance * Tolerance))
            {
                found.Add(point);
            }
        }

        return [.. found];
    }

    /// <summary>
    /// Выпуклости, не дающие телу встать туда, где у него нет числа: на ребро монеты
    /// или на торец бочонка. У настоящих костей эти места тоже скруглены.
    /// </summary>
    private static IEnumerable<Vector3> Bulges(DieMesh mesh)
    {
        const float RimBulge = 1.05f;
        const float CapBulge = 0.32f;

        foreach (var face in mesh.Faces.Where(face => !face.HasValue))
        {
            if (mesh.Shape == DieShape.Coin)
            {
                yield return (face.Vertices[0] + face.Vertices[^1]) / 2 * RimBulge;
            }
            else if (mesh.Shape == DieShape.Barrel)
            {
                yield return face.Center + (face.Normal * CapBulge);
            }
        }
    }

    private static IEnumerable<LabelSpot> CreateSpots(DieMesh mesh, bool readsFromBelow)
    {
        for (var index = 0; index < mesh.Faces.Count; index++)
        {
            var face = mesh.Faces[index];

            if (!face.HasValue)
            {
                continue;
            }

            var room = face.Vertices
                .Select((vertex, corner) => DistanceToLine(face.Center, vertex, face.Vertices[(corner + 1) % face.Vertices.Count]))
                .Min();

            if (!readsFromBelow)
            {
                yield return new LabelSpot(index, index, face.Center, UpOf(mesh.Shape, face), room * 0.92f);
                continue;
            }

            foreach (var feature in FeaturesOf(mesh.Shape, face))
            {
                var direction = feature - face.Center;

                // Значение угла — у грани, лежащей напротив него.
                var opposite = Enumerable.Range(0, mesh.Faces.Count)
                    .Where(candidate => mesh.Faces[candidate].HasValue)
                    .MinBy(candidate => Vector3.Dot(mesh.Faces[candidate].Normal, Vector3.Normalize(feature)));

                yield return new LabelSpot(
                    index,
                    opposite,
                    face.Center + (direction * (mesh.Shape == DieShape.Tetrahedron ? 0.46f : 0.52f)),
                    Vector3.Normalize(direction),
                    Math.Min(room, direction.Length()) * 0.62f);
            }
        }
    }

    private static IEnumerable<Vector3> FeaturesOf(DieShape shape, DieFace face)
    {
        if (shape == DieShape.Tetrahedron)
        {
            return face.Vertices;
        }

        // У бочонка — два длинных ребра боковой грани: они идут вдоль его оси Z.
        return Enumerable.Range(0, face.Vertices.Count)
            .Select(index => (From: face.Vertices[index], To: face.Vertices[(index + 1) % face.Vertices.Count]))
            .Where(edge => MathF.Abs(edge.From.Z - edge.To.Z) > Tolerance)
            .Select(edge => (edge.From + edge.To) / 2);
    }

    private static Vector3 UpOf(DieShape shape, DieFace face)
    {
        var towards = shape switch
        {
            // Число бочонка читается вдоль его оси.
            DieShape.Barrel => Vector3.Cross(Vector3.UnitZ, face.Normal),
            DieShape.Trapezohedron => face.Vertices.MaxBy(vertex => MathF.Abs(vertex.Z)) - face.Center,
            DieShape.Cube => ((face.Vertices[0] + face.Vertices[1]) / 2) - face.Center,
            _ => face.Vertices[0] - face.Center,
        };

        return Vector3.Normalize(towards - (face.Normal * Vector3.Dot(towards, face.Normal)));
    }

    private static float DistanceToLine(Vector3 point, Vector3 from, Vector3 to) =>
        Vector3.Cross(point - from, Vector3.Normalize(to - from)).Length();

    /// <summary>Складывает объём и инерцию из пирамид с вершиной в центре тела.</summary>
    private static (float Volume, Vector3 Inertia) Measure(DieMesh mesh)
    {
        var volume = 0f;
        var squares = Vector3.Zero;

        foreach (var face in mesh.Faces)
        {
            for (var index = 1; index < face.Vertices.Count - 1; index++)
            {
                var (a, b, c) = (face.Vertices[0], face.Vertices[index], face.Vertices[index + 1]);
                var part = MathF.Abs(Vector3.Dot(a, Vector3.Cross(b, c))) / 6;

                volume += part;
                squares += ((a * a) + (b * b) + (c * c) + (a * b) + (a * c) + (b * c)) * (part / 10);
            }
        }

        return (volume, new Vector3(squares.Y + squares.Z, squares.X + squares.Z, squares.X + squares.Y));
    }
}
