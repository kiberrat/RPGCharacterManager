using System.Numerics;

namespace RPGCharacterManager.UI.DiceScene;

/// <summary>
/// Расчёт броска как движения твёрдых тел: тяжесть, удары о стол и бортики,
/// трение, качение и столкновения кубиков друг с другом.
///
/// Бросок рассчитывается целиком до показа. Кадры потом лишь читают готовый путь,
/// поэтому задержка интерфейса не меняет движения, а итог известен заранее.
/// </summary>
internal sealed class DiceSimulation
{
    /// <summary>Сколько положений в секунду сохраняется.</summary>
    public const int FramesPerSecond = 60;

    private const int StepsPerFrame = 4;
    private const float Step = 1f / (FramesPerSecond * StepsPerFrame);

    // Настоящая тяжесть в масштабе кубика уронила бы его за два кадра: бросок замедлен.
    private const float Gravity = 46f;

    private const float WallBounce = 0.5f;

    // Скользкие бортики и бока не дают кубику остаться прислонённым на ребре.
    private const float SideFriction = 0.06f;

    private const float BounceThreshold = 1.4f;
    private const float Slop = 0.004f;
    private const float Correction = 0.3f;
    private const float RestSpeed = 0.16f;
    private const float RestSpin = 0.22f;
    private const float RestDelay = 0.09f;
    private const float WakeSpeed = 0.5f;

    private const int FewDice = 12;
    private const float LongThrow = 2.9f;
    private const float TimeLimit = 6.5f;

    private readonly Body[] _bodies;
    private readonly List<Contact> _contacts = [];
    private readonly List<Overlap> _overlaps = [];
    private readonly Random _random;
    private readonly float _halfWidth;
    private readonly float _halfDepth;
    private readonly int _iterations;
    private readonly float _braking;

    private DiceSimulation(DieSolid[] solids, int seed)
    {
        const float RoomPerDie = 13f;
        const float SmallestDepth = 2.5f;
        const float Proportion = 1.5f;

        // Стол растёт вместе с горстью: каждому кубику нужно место, чтобы лечь.
        _halfDepth = MathF.Max(SmallestDepth, MathF.Sqrt(solids.Length * RoomPerDie / (4 * Proportion)));
        _halfWidth = _halfDepth * Proportion;
        _random = new Random(seed);

        // Большая горсть останавливается раньше: ждать каждый из десятков кубиков скучно.
        _iterations = solids.Length > FewDice ? 6 : 10;
        _braking = 1 + (MathF.Max(0, solids.Length - FewDice) / 24f);
        _bodies = [.. solids.Select(solid => new Body(solid))];

        Launch();
    }

    /// <summary>
    /// Рассчитывает бросок, перебирая полёты, пока не найдёт такой, где все кубики
    /// легли ровно и достаточно быстро. Число граней наверху на выбор не влияет.
    /// </summary>
    /// <param name="solids">Бросаемые тела.</param>
    /// <param name="seed">Зерно полёта.</param>
    /// <returns>Рассчитанный бросок.</returns>
    public static Result RunBest(DieSolid[] solids, int seed)
    {
        var attempts = solids.Length <= FewDice ? 6 : solids.Length <= FewDice * 2 ? 2 : 1;
        Result? best = null;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var result = new DiceSimulation(solids, unchecked(seed + (attempt * 7919))).Run();

            if (result.Forced == 0 && result.RestTime <= LongThrow)
            {
                return result;
            }

            if (best is null
                || result.Forced < best.Forced
                || (result.Forced == best.Forced && result.RestTime < best.RestTime))
            {
                best = result;
            }
        }

        return best!;
    }

    /// <summary>Определяет грань, задающую результат: верхнюю либо нижнюю.</summary>
    /// <param name="solid">Тело.</param>
    /// <param name="rotation">Его поворот.</param>
    /// <returns>Номер грани.</returns>
    public static int LandedFace(DieSolid solid, Quaternion rotation)
    {
        var direction = Vector3.Transform(
            solid.ReadsFromBelow ? -Vector3.UnitY : Vector3.UnitY,
            Quaternion.Conjugate(rotation));

        var found = 0;
        var best = float.NegativeInfinity;

        for (var index = 0; index < solid.Mesh.Faces.Count; index++)
        {
            var face = solid.Mesh.Faces[index];
            var alignment = Vector3.Dot(face.Normal, direction);

            if (alignment > best && (face.HasValue || solid.IsBall))
            {
                best = alignment;
                found = index;
            }
        }

        return found;
    }

    private void Launch()
    {
        const float Spacing = 2.35f;
        const int Layers = 3;

        var rows = Math.Max(1, (int)((_halfDepth - 1.1f) * 2 / Spacing) + 1);
        var perColumn = rows * Math.Min(Layers, 1 + (_bodies.Length / (rows * 2)));

        for (var index = 0; index < _bodies.Length; index++)
        {
            var body = _bodies[index];
            var material = body.Solid.Material;
            var column = index / perColumn;
            var place = index % perColumn;
            var row = place % rows;
            var inColumn = Math.Min(rows, _bodies.Length - (column * perColumn));

            body.Position = new Vector3(
                -_halfWidth - 1.6f - (column * Spacing) - Vary(0.2f),
                2.6f + (place / rows * Spacing) + Vary(0.4f),
                ((row - ((inColumn - 1) / 2f)) * Spacing) + Vary(inColumn == 1 ? _halfDepth * 0.45f : 0.1f));

            // Чем длиннее стол, тем сильнее бросок: иначе горсть не долетит до середины.
            var speed = material.Speed * (0.85f + ((float)_random.NextDouble() * 0.35f)) * MathF.Pow(_halfWidth / 3.75f, 0.4f);

            body.Velocity = new Vector3(speed, material.Toss + Vary(1f), Vary(3f));
            body.Rotation = Quaternion.CreateFromYawPitchRoll(Vary(MathF.PI), Vary(MathF.PI), Vary(MathF.PI));

            // Кубик крутится по ходу движения, а рука добавляет случайный перекос.
            var axis = Vector3.Normalize(new Vector3(Vary(0.7f), Vary(0.5f), -1));
            body.Spin = axis * material.Spin * (0.8f + ((float)_random.NextDouble() * 0.4f));
        }
    }

    private float Vary(float range) => ((float)_random.NextDouble() - 0.5f) * 2 * range;

    private Result Run()
    {
        var paths = _bodies.Select(_ => new List<DiePose>(200)).ToArray();
        var time = 0f;

        while (true)
        {
            for (var index = 0; index < _bodies.Length; index++)
            {
                paths[index].Add(new DiePose(_bodies[index].Position, _bodies[index].Rotation));
            }

            if (time >= TimeLimit || Array.TrueForAll(_bodies, body => body.IsAsleep))
            {
                break;
            }

            for (var step = 0; step < StepsPerFrame; step++)
            {
                Advance(time);
                time += Step;
            }
        }

        var forced = 0;

        for (var index = 0; index < _bodies.Length; index++)
        {
            forced += _bodies[index].IsAsleep ? 0 : 1;
            LayFlat(_bodies[index], paths[index]);
        }

        return new Result([.. paths.Select(path => path.ToArray())], _halfWidth, _halfDepth, time, forced);
    }

    private void Advance(float time)
    {
        foreach (var body in _bodies)
        {
            if (!body.IsAsleep)
            {
                body.Velocity -= new Vector3(0, Gravity * Step, 0);
                body.UpdateSamples();
            }

            body.IsGrounded = false;
        }

        _contacts.Clear();
        _overlaps.Clear();

        for (var index = 0; index < _bodies.Length; index++)
        {
            if (!_bodies[index].IsAsleep)
            {
                CollideWithTable(index, time);
            }
        }

        CollidePairs();

        // Массы берутся после всех столкновений: удар мог разбудить лежавший кубик,
        // а расчёт с его прежней, бесконечной массой раскидал бы всю горсть.
        foreach (var contact in _contacts)
        {
            contact.Prepare();
        }

        for (var iteration = 0; iteration < _iterations; iteration++)
        {
            foreach (var contact in _contacts)
            {
                Resolve(contact);
            }
        }

        foreach (var body in _bodies)
        {
            if (!body.IsAsleep)
            {
                body.Move(Step);
            }
        }

        foreach (var overlap in _overlaps)
        {
            Separate(overlap);
        }

        for (var index = 0; index < _bodies.Length; index++)
        {
            Calm(_bodies[index], time);
        }
    }

    private void CollideWithTable(int index, float time)
    {
        var body = _bodies[index];

        Touch(index, Vector3.UnitY, 0, body.Solid.Material.Bounce, body.Solid.Material.Friction);

        var inside = _halfWidth - body.Radius;

        // Кубик влетает из-за левого края, поэтому левый бортик вырастает за его спиной.
        body.HasEntered |= body.Position.X > -inside;

        if (body.HasEntered)
        {
            Touch(index, Vector3.UnitX, -_halfWidth, WallBounce, SideFriction);
        }
        else if (time > 0.6f)
        {
            body.Velocity += new Vector3(14 * Step, 0, 0);
        }

        Touch(index, -Vector3.UnitX, -_halfWidth, WallBounce, SideFriction);
        Touch(index, Vector3.UnitZ, -_halfDepth, WallBounce, SideFriction);
        Touch(index, -Vector3.UnitZ, -_halfDepth, WallBounce, SideFriction);
    }

    private void Touch(int index, Vector3 normal, float offset, float bounce, float friction)
    {
        var body = _bodies[index];

        if (Vector3.Dot(body.Position, normal) - offset > body.Reach)
        {
            return;
        }

        var deepest = float.NegativeInfinity;

        if (body.Solid.IsBall)
        {
            deepest = AddTouch(body, body.Position - (normal * body.Radius), normal, offset, bounce, friction, deepest);
        }
        else
        {
            foreach (var foot in body.Feet)
            {
                deepest = AddTouch(body, foot, normal, offset, bounce, friction, deepest);
            }
        }

        if (deepest > -Slop)
        {
            body.IsGrounded |= normal.Y > 0;
            _overlaps.Add(new Overlap(body, null, normal, deepest));
        }
    }

    private float AddTouch(
        Body body, Vector3 point, Vector3 normal, float offset, float bounce, float friction, float deepest)
    {
        var depth = offset - Vector3.Dot(point, normal);

        if (depth > -Slop)
        {
            _contacts.Add(new Contact(body, null, point, normal, bounce, friction));
        }

        return MathF.Max(deepest, depth);
    }

    private void CollidePairs()
    {
        for (var first = 0; first < _bodies.Length; first++)
        {
            for (var second = first + 1; second < _bodies.Length; second++)
            {
                var a = _bodies[first];
                var b = _bodies[second];
                var reach = a.Radius + b.Radius;

                if ((a.IsAsleep && b.IsAsleep) || Vector3.DistanceSquared(a.Position, b.Position) > reach * reach)
                {
                    continue;
                }

                var before = _contacts.Count;
                var deepest = new Overlap(a, b, Vector3.UnitY, float.NegativeInfinity);

                if (a.Solid.IsBall && b.Solid.IsBall)
                {
                    AddBalls(a, b, ref deepest);
                }
                else if (a.Solid.IsBall)
                {
                    AddBallAndSolid(a, b, ref deepest);
                }
                else if (b.Solid.IsBall)
                {
                    AddBallAndSolid(b, a, ref deepest);
                }
                else
                {
                    AddProbes(a, b, ref deepest);
                    AddProbes(b, a, ref deepest);
                }

                if (_contacts.Count > before)
                {
                    _overlaps.Add(deepest);
                    WakeOnHit(a, b, deepest.Normal);
                }
            }
        }
    }

    private static void WakeOnHit(Body a, Body b, Vector3 normal)
    {
        if (MathF.Abs(Vector3.Dot(a.Velocity - b.Velocity, normal)) > WakeSpeed)
        {
            a.Wake();
            b.Wake();
        }
    }

    // Точки одного кубика, оказавшиеся внутри другого, выталкиваются через ближайшую грань.
    private void AddProbes(Body body, Body other, ref Overlap deepest)
    {
        var back = Quaternion.Conjugate(other.Rotation);
        var towards = other.Position - body.Position;

        foreach (var probe in body.Probes)
        {
            var offset = probe - other.Position;

            // Дальняя от соседа половина тела коснуться его не может.
            if (Vector3.Dot(probe - body.Position, towards) <= 0 || offset.LengthSquared() > other.Radius * other.Radius)
            {
                continue;
            }

            var local = Vector3.Transform(offset, back) / other.Radius;
            var distance = float.NegativeInfinity;
            var normal = Vector3.UnitY;

            foreach (var plane in other.Solid.Planes)
            {
                var gap = Plane.DotCoordinate(plane, local);

                if (gap > distance)
                {
                    distance = gap;
                    normal = plane.Normal;

                    if (gap > 0)
                    {
                        break;
                    }
                }
            }

            if (distance <= 0)
            {
                AddPair(body, other, probe, Vector3.Transform(normal, other.Rotation), -distance * other.Radius, ref deepest);
            }
        }
    }

    private void AddBalls(Body a, Body b, ref Overlap deepest)
    {
        var offset = a.Position - b.Position;
        var normal = Direction(offset);

        AddPair(a, b, b.Position + (normal * b.Radius), normal, a.Radius + b.Radius - offset.Length(), ref deepest);
    }

    private void AddBallAndSolid(Body ball, Body solid, ref Overlap deepest)
    {
        const int Rounds = 8;

        // Ближайшая к шару точка многогранника: центр шара по очереди опускается на нарушенные грани.
        var center = Vector3.Transform(ball.Position - solid.Position, Quaternion.Conjugate(solid.Rotation)) / solid.Radius;
        var nearest = center;

        for (var round = 0; round < Rounds; round++)
        {
            foreach (var plane in solid.Solid.Planes)
            {
                var gap = Plane.DotCoordinate(plane, nearest);

                if (gap > 0)
                {
                    nearest -= plane.Normal * gap;
                }
            }
        }

        var offset = (center - nearest) * solid.Radius;
        var depth = ball.Radius - offset.Length();

        if (depth > 0)
        {
            var normal = offset.LengthSquared() > 1e-8f
                ? Vector3.Transform(Direction(offset), solid.Rotation)
                : Direction(ball.Position - solid.Position);

            AddPair(ball, solid, ball.Position - (normal * ball.Radius), normal, depth, ref deepest);
        }
    }

    private void AddPair(Body body, Body other, Vector3 point, Vector3 normal, float depth, ref Overlap deepest)
    {
        var bounce = (body.Solid.Material.Bounce + other.Solid.Material.Bounce) / 2;
        _contacts.Add(new Contact(body, other, point, normal, bounce, SideFriction));

        if (depth > deepest.Depth)
        {
            deepest = new Overlap(body, other, normal, depth);
        }
    }

    private static Vector3 Direction(Vector3 offset) =>
        offset.LengthSquared() > 1e-8f ? Vector3.Normalize(offset) : Vector3.UnitX;

    private static void Resolve(Contact contact)
    {
        var speed = contact.RelativeVelocity();
        var normalSpeed = Vector3.Dot(speed, contact.Normal);
        var push = (contact.TargetSpeed - normalSpeed) * contact.NormalMass;
        var total = MathF.Max(contact.Push + push, 0);

        contact.Apply(contact.Normal * (total - contact.Push));
        contact.Push = total;

        speed = contact.RelativeVelocity();
        var slide = speed - (contact.Normal * Vector3.Dot(speed, contact.Normal));
        var slideSpeed = slide.Length();

        if (slideSpeed < 1e-5f)
        {
            return;
        }

        var wanted = contact.Drag - (slide * contact.MassAlong(slide / slideSpeed));
        var limit = contact.Friction * contact.Push;
        var length = wanted.Length();

        if (length > limit)
        {
            wanted *= length > 0 ? limit / length : 0;
        }

        contact.Apply(wanted - contact.Drag);
        contact.Drag = wanted;
    }

    private static void Separate(Overlap overlap)
    {
        var share = overlap.Body.InverseMass + (overlap.Other?.InverseMass ?? 0);

        if (overlap.Depth <= Slop || share <= 0)
        {
            return;
        }

        var shift = overlap.Normal * ((overlap.Depth - Slop) * Correction / share);
        overlap.Body.Position += shift * overlap.Body.InverseMass;

        if (overlap.Other is { } other)
        {
            other.Position -= shift * other.InverseMass;
        }
    }

    /// <summary>
    /// Останавливает успокоившийся кубик. Замерший на ребре или на соседе
    /// получает лёгкий толчок и падает на грань.
    /// </summary>
    private void Calm(Body body, float time)
    {
        if (body.IsAsleep)
        {
            return;
        }

        if (body.IsGrounded)
        {
            body.Spin *= MathF.Exp(-body.Solid.Material.Rolling * _braking * Step * (1 + (time * time * 0.5f)));

            if (body.Solid.IsBall)
            {
                body.Velocity *= MathF.Exp(-body.Solid.Material.Rolling * _braking * Step * (1 + (time * time * 0.5f)));
            }
        }

        var isSlow = body.Velocity.LengthSquared() < RestSpeed * RestSpeed
            && body.Spin.LengthSquared() < RestSpin * RestSpin;

        body.Quiet = isSlow ? body.Quiet + Step : 0;

        if (body.Quiet < RestDelay)
        {
            return;
        }

        if (IsFlat(body) && body.HasEntered)
        {
            body.Sleep();
            return;
        }

        body.Quiet = 0;
        body.Nudges++;

        // Каждый следующий толчок сильнее: застрявший в тесноте кубик должен выбраться.
        var strength = MathF.Min(1 + (body.Nudges * 0.5f), 3.5f);
        var direction = WayOut(body);
        body.Velocity += (direction * 2.2f * strength) + new Vector3(0, 2.2f * strength, 0);
        body.Spin += Vector3.Cross(Vector3.UnitY, direction) * 4;
    }

    /// <summary>Возвращает направление от соседей и бортиков, мешающих кубику лечь.</summary>
    private Vector3 WayOut(Body body)
    {
        const float Reach = 2.6f;
        var way = new Vector3(Vary(0.4f), 0, Vary(0.4f));

        foreach (var other in _bodies)
        {
            var offset = (body.Position - other.Position) with { Y = 0 };
            var distance = offset.Length();

            if (other != body && distance is > 0.01f and < Reach)
            {
                way += offset / distance * (Reach - distance);
            }
        }

        way.X += Inward(body.Position.X, _halfWidth);
        way.Z += Inward(body.Position.Z, _halfDepth);

        return Direction(way);

        static float Inward(float place, float edge) =>
            -MathF.Sign(place) * MathF.Max(0, Reach - (edge - MathF.Abs(place)));
    }

    private static bool IsFlat(Body body)
    {
        const float NearlyFlat = 0.9985f;

        if (body.Position.Y > RestHeight(body) + 0.05f)
        {
            return false;
        }

        return body.Solid.IsBall || Vector3.Dot(BottomNormal(body, body.Rotation), -Vector3.UnitY) > NearlyFlat;
    }

    private static float RestHeight(Body body) => body.Solid.IsBall
        ? body.Radius
        : body.Radius * body.Solid.Planes.Where((_, index) => body.Solid.Mesh.Faces[index].HasValue).Max(plane => -plane.D);

    private static Vector3 BottomNormal(Body body, Quaternion rotation)
    {
        var landed = body.Solid.Mesh.Faces[LandedFace(body.Solid, rotation)].Normal;
        var world = Vector3.Transform(landed, rotation);

        return body.Solid.ReadsFromBelow ? world : -world;
    }

    /// <summary>
    /// Убирает последние доли градуса наклона, размазывая поправку по концу пути.
    /// </summary>
    private static void LayFlat(Body body, List<DiePose> path)
    {
        const int Frames = 14;
        var last = path[^1];
        var bottom = BottomNormal(body, last.Rotation);
        var axis = Vector3.Cross(bottom, -Vector3.UnitY);
        var angle = MathF.Atan2(axis.Length(), -bottom.Y);
        var tilt = axis.LengthSquared() > 1e-12f
            ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle)
            : Quaternion.Identity;
        var lift = RestHeight(body) - last.Position.Y;
        var count = Math.Min(Frames, path.Count);

        for (var index = 0; index < count; index++)
        {
            var part = (index + 1) / (float)count;
            part = part * part * (3 - (2 * part));
            var position = path.Count - count + index;
            var pose = path[position];

            path[position] = new DiePose(
                pose.Position + new Vector3(0, lift * part, 0),
                Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, tilt, part) * pose.Rotation));
        }
    }

    /// <summary>Итог расчёта.</summary>
    /// <param name="Paths">Путь каждого кубика по кадрам.</param>
    /// <param name="HalfWidth">Половина ширины стола.</param>
    /// <param name="HalfDepth">Половина глубины стола.</param>
    /// <param name="RestTime">Время полной остановки.</param>
    /// <param name="Forced">Сколько кубиков не успели лечь сами.</param>
    public sealed record Result(DiePose[][] Paths, float HalfWidth, float HalfDepth, float RestTime, int Forced);

    private readonly record struct Overlap(Body Body, Body? Other, Vector3 Normal, float Depth);

    private sealed class Contact
    {
        private readonly Body _body;
        private readonly Body? _other;
        private readonly Vector3 _arm;
        private readonly Vector3 _otherArm;

        public Contact(Body body, Body? other, Vector3 point, Vector3 normal, float bounce, float friction)
        {
            _body = body;
            _other = other;
            _arm = point - body.Position;
            _otherArm = other is null ? default : point - other.Position;
            Normal = normal;
            Friction = friction;

            var approach = Vector3.Dot(RelativeVelocity(), normal);
            TargetSpeed = approach < -BounceThreshold ? -approach * bounce : 0;
        }

        public Vector3 Normal { get; }

        public float Friction { get; }

        public float NormalMass { get; private set; }

        public float TargetSpeed { get; }

        public float Push { get; set; }

        public Vector3 Drag { get; set; }

        public void Prepare() => NormalMass = MassAlong(Normal);

        public Vector3 RelativeVelocity() => _body.VelocityAt(_arm) - (_other?.VelocityAt(_otherArm) ?? Vector3.Zero);

        public float MassAlong(Vector3 direction)
        {
            var total = _body.Yield(_arm, direction) + (_other?.Yield(_otherArm, direction) ?? 0);
            return total > 0 ? 1 / total : 0;
        }

        public void Apply(Vector3 impulse)
        {
            _body.Push(_arm, impulse);
            _other?.Push(_otherArm, -impulse);
        }
    }

    private sealed class Body
    {
        private readonly float _inverseMass;
        private readonly Vector3 _inertia;

        public Body(DieSolid solid)
        {
            Solid = solid;
            Radius = solid.Material.Size;
            Feet = new Vector3[solid.Feet.Length];
            Probes = new Vector3[solid.Probes.Length];

            // Выпуклости торцов выступают за радиус тела.
            Reach = Radius * Math.Max(1, solid.Feet.Select(foot => foot.Length()).DefaultIfEmpty(1).Max()) + Slop;

            var cube = Radius * Radius * Radius;
            _inverseMass = 1 / (solid.Material.Density * solid.Volume * cube);
            _inertia = solid.Inertia * (solid.Material.Density * cube * Radius * Radius);
        }

        public DieSolid Solid { get; }

        public float Radius { get; }

        public float Reach { get; }

        public Vector3[] Feet { get; }

        public Vector3[] Probes { get; }

        public Vector3 Position { get; set; }

        public Quaternion Rotation { get; set; } = Quaternion.Identity;

        public Vector3 Velocity { get; set; }

        public Vector3 Spin { get; set; }

        public bool HasEntered { get; set; }

        public bool IsGrounded { get; set; }

        public bool IsAsleep { get; private set; }

        public float Quiet { get; set; }

        public int Nudges { get; set; }

        public float InverseMass => IsAsleep ? 0 : _inverseMass;

        public void Sleep()
        {
            Velocity = Vector3.Zero;
            Spin = Vector3.Zero;
            IsAsleep = true;
        }

        public void Wake()
        {
            IsAsleep = false;
            Quiet = 0;
        }

        public void UpdateSamples()
        {
            for (var index = 0; index < Feet.Length; index++)
            {
                Feet[index] = Position + Vector3.Transform(Solid.Feet[index] * Radius, Rotation);
            }

            for (var index = 0; index < Probes.Length; index++)
            {
                Probes[index] = Position + Vector3.Transform(Solid.Probes[index] * Radius, Rotation);
            }
        }

        public void Move(float step)
        {
            Position += Velocity * step;

            // Сохраняется момент импульса, а не скорость вращения: поэтому монета
            // и бочонок покачиваются на лету, как настоящие.
            var momentum = Vector3.Transform(Vector3.Transform(Spin, Quaternion.Conjugate(Rotation)) * _inertia, Rotation);
            var angle = Spin.Length() * step;

            if (angle > 1e-7f)
            {
                Rotation = Quaternion.Normalize(
                    Quaternion.CreateFromAxisAngle(Vector3.Normalize(Spin), angle) * Rotation);
            }

            Spin = Turn(momentum);
        }

        public Vector3 VelocityAt(Vector3 arm) => Velocity + Vector3.Cross(Spin, arm);

        public float Yield(Vector3 arm, Vector3 direction)
        {
            if (IsAsleep)
            {
                return 0;
            }

            var lever = Vector3.Cross(arm, direction);
            return _inverseMass + Vector3.Dot(lever, Turn(lever));
        }

        public void Push(Vector3 arm, Vector3 impulse)
        {
            if (!IsAsleep)
            {
                Velocity += impulse * _inverseMass;
                Spin += Turn(Vector3.Cross(arm, impulse));
            }
        }

        private Vector3 Turn(Vector3 momentum) =>
            Vector3.Transform(Vector3.Transform(momentum, Quaternion.Conjugate(Rotation)) / _inertia, Rotation);
    }
}
