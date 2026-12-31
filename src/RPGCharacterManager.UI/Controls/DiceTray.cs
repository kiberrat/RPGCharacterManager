using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using RPGCharacterManager.UI.DiceScene;

namespace RPGCharacterManager.UI.Controls;

/// <summary>
/// Стол для бросков: объёмные кубики катятся по нему, стукаются и замирают.
///
/// Движение целиком рассчитано заранее (<see cref="DiceThrow"/>), здесь оно только
/// показывается: камера смотрит на стол сверху и наискось, а когда кубики улеглись,
/// приближается к ним, чтобы выпавшие числа легко читались.
/// </summary>
public sealed class DiceTray : Control
{
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(16);

    /// <summary>Наклон камеры: почти сверху, иначе верхнюю грань не прочесть.</summary>
    private const float CameraPitch = 1.08f;

    /// <summary>Наибольший радиус кубика вблизи относительно высоты стола.</summary>
    private const float LargestDie = 0.27f;

    private const double AmbientLight = 0.34;
    private const double ShadowFactor = 0.42;
    private const double HighlightMix = 0.32;
    private const int ShadeCount = 32;

    private const double LabelBaseSize = 48;

    /// <summary>Доля высоты шрифта, которую занимают сами цифры.</summary>
    private const double DigitHeight = 0.72;

    private const double SmallestLabel = 4;
    private const float SmallestResult = 8.5f;
    private const double ResultOutline = 2.2;
    private const double ResultSaturation = 0.85;

    /// <summary>
    /// Наименьшая насыщенность кубика, при которой противоположный оттенок
    /// ещё имеет смысл. У серого кубика оттенка нет, и его нечему противопоставить.
    /// </summary>
    private const double ColorfulEnough = 0.15;

    /// <summary>Цвет выпавшего числа на кубике без собственного оттенка.</summary>
    private static readonly Color NeutralResultColor = Color.FromRgb(0xFF, 0xD2, 0x4A);

    private static readonly Vector3 LightDirection = Vector3.Normalize(new Vector3(-0.45f, 1f, -0.35f));
    private static readonly Vector3 Forward = new(0, -MathF.Sin(CameraPitch), -MathF.Cos(CameraPitch));
    private static readonly Vector3 CameraUp = new(0, MathF.Cos(CameraPitch), -MathF.Sin(CameraPitch));

    // Стол темнее своего окружения при любом оформлении: свет собран в середине.
    private static readonly IBrush TableBrush = new ImmutableRadialGradientBrush(
        [
            new ImmutableGradientStop(0, Color.FromArgb(0x24, 0, 0, 0)),
            new ImmutableGradientStop(1, Color.FromArgb(0x66, 0, 0, 0)),
        ],
        radiusX: new RelativeScalar(0.75, RelativeUnit.Relative),
        radiusY: new RelativeScalar(0.85, RelativeUnit.Relative));

    private static readonly ImmutableSolidColorBrush ShadowBrush = new(Colors.Black);

    private readonly List<(ThrownDie Die, DiePose Pose, float Depth)> _order = [];
    private readonly List<Point> _outline = [];
    private readonly Dictionary<string, FormattedText> _labels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Geometry> _outlines = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();

    private ImmutableSolidColorBrush[]? _shades;
    private IPen[]? _edges;
    private IBrush? _ball;
    private ImmutableSolidColorBrush? _result;
    private IPen? _resultOutline;

    /// <summary>Рассчитанный бросок, показываемый на столе.</summary>
    public static readonly StyledProperty<DiceThrow?> ThrowProperty =
        AvaloniaProperty.Register<DiceTray, DiceThrow?>(nameof(Throw));

    /// <summary>Показывать полёт кубика. Без него кубик появляется сразу лежащим.</summary>
    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<DiceTray, bool>(nameof(IsAnimated), true);

    /// <summary>Цвет кубика по умолчанию: обычно акцентный цвет оформления.</summary>
    public static readonly StyledProperty<Color> DieColorProperty =
        AvaloniaProperty.Register<DiceTray, Color>(nameof(DieColor), Color.FromRgb(0x0A, 0x84, 0xFF));

    /// <summary>
    /// Цвет брошенного кубика, заданный пользователем при его создании.
    /// Пустое значение означает, что кубик рисуется цветом оформления.
    /// </summary>
    public static readonly StyledProperty<Color?> CustomColorProperty =
        AvaloniaProperty.Register<DiceTray, Color?>(nameof(CustomColor));

    /// <summary>Создаёт стол для бросков.</summary>
    public DiceTray()
    {
        ClipToBounds = true;
        _timer = new DispatcherTimer(FrameInterval, DispatcherPriority.Render, OnFrame);
        _timer.Stop();
    }

    /// <summary>Рассчитанный бросок, показываемый на столе.</summary>
    public DiceThrow? Throw
    {
        get => GetValue(ThrowProperty);
        set => SetValue(ThrowProperty, value);
    }

    /// <summary>Показывать полёт кубика.</summary>
    public bool IsAnimated
    {
        get => GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    /// <summary>Цвет кубика по умолчанию.</summary>
    public Color DieColor
    {
        get => GetValue(DieColorProperty);
        set => SetValue(DieColorProperty, value);
    }

    /// <summary>Цвет брошенного кубика, заданный пользователем при его создании.</summary>
    public Color? CustomColor
    {
        get => GetValue(CustomColorProperty);
        set => SetValue(CustomColorProperty, value);
    }

    private Color Paint => CustomColor ?? DieColor;

    private ImmutableSolidColorBrush ResultBrush => _result ??= new ImmutableSolidColorBrush(HighlightColor(Paint));

    private IPen ResultPen => _resultOutline ??= new ImmutablePen(
        new ImmutableSolidColorBrush(ContrastColor(Paint)),
        ResultOutline);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var size = Bounds.Size;

        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        const double Corner = 10;
        var table = new RoundedRect(new Rect(size), Corner);
        context.DrawRectangle(TableBrush, null, table);

        if (Throw is not { Dice.Count: > 0 } thrown)
        {
            return;
        }

        using var clip = context.PushClip(table);

        // Пока таймер работает, время берётся у секундомера; после остановки
        // и при отключённом показе кубики просто лежат.
        var time = _timer.IsEnabled ? _clock.Elapsed.TotalSeconds : thrown.Duration.TotalSeconds;
        var focus = (float)Math.Clamp((time - thrown.RestTime) / DiceThrow.FocusTime, 0, 1);
        focus = focus * focus * (3 - (2 * focus));

        var camera = Camera.Between(WholeTable(thrown, size), Closeup(thrown, size), focus);

        _order.Clear();

        foreach (var die in thrown.Dice)
        {
            var pose = die.PoseAt(time);
            DrawShadow(context, camera, die, pose);
            _order.Add((die, pose, camera.DepthOf(pose.Position)));
        }

        // Дальние кубики рисуются первыми и закрываются ближними.
        _order.Sort(static (left, right) => right.Depth.CompareTo(left.Depth));

        foreach (var (die, pose, _) in _order)
        {
            if (die.Solid.IsBall)
            {
                DrawBall(context, camera, die, pose, focus);
            }
            else
            {
                DrawSolid(context, camera, die, pose, focus);
            }
        }

        if (thrown.Hidden > 0)
        {
            DrawHidden(context, size, thrown.Hidden);
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ThrowProperty)
        {
            _timer.Stop();
            _clock.Reset();

            if (Throw is not null && IsAnimated)
            {
                _clock.Start();
                _timer.Start();
            }

            InvalidateVisual();
        }
        else if (change.Property == DieColorProperty || change.Property == CustomColorProperty)
        {
            // Цвет чисел подбирается по цвету кубика, поэтому надписи готовятся заново.
            _shades = null;
            _edges = null;
            _ball = null;
            _result = null;
            _resultOutline = null;
            _labels.Clear();
            InvalidateVisual();
        }
        else if (change.Property == TextElement.FontFamilyProperty)
        {
            _labels.Clear();
            _outlines.Clear();
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Таймер продолжал бы будить поток интерфейса и после закрытия панели.
        _timer.Stop();
        _clock.Stop();

        base.OnDetachedFromVisualTree(e);
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (Throw is not { } thrown || _clock.Elapsed >= thrown.Duration)
        {
            _timer.Stop();
            _clock.Stop();
        }

        InvalidateVisual();
    }

    private static Camera WholeTable(DiceThrow thrown, Size size)
    {
        var (width, depth) = (thrown.HalfWidth, thrown.HalfDepth);

        return Camera.Fit(
            size,
            Vector3.Zero,
            [new(-width, 0, -depth), new(width, 0, -depth), new(-width, 0, depth), new(width, 0, depth)],
            0);
    }

    private static Camera Closeup(DiceThrow thrown, Size size)
    {
        const float Margin = 1.12f;
        var points = new List<Vector3>(thrown.Dice.Count * 4);
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));

        foreach (var die in thrown.Dice)
        {
            var center = die.PoseAt(double.MaxValue).Position;
            var radius = die.Solid.Material.Size * Margin;

            points.Add(center + new Vector3(radius, 0, 0));
            points.Add(center - new Vector3(radius, 0, 0));
            points.Add(center + (CameraUp * radius));
            points.Add(center - (CameraUp * radius));
            low = Vector3.Min(low, center);
            high = Vector3.Max(high, center);
        }

        return Camera.Fit(size, (low + high) / 2, points, LargestDie);
    }

    /// <summary>Рисует тень: очертание кубика, спроецированное светом на стол.</summary>
    private void DrawShadow(DrawingContext context, Camera camera, ThrownDie die, DiePose pose)
    {
        const double GroundOpacity = 0.42;
        const float Fading = 0.35f;
        const int Segments = 20;

        var size = die.Solid.Material.Size;
        _outline.Clear();

        if (die.Solid.IsBall)
        {
            for (var index = 0; index < Segments; index++)
            {
                var (sine, cosine) = MathF.SinCos(MathF.Tau * index / Segments);
                _outline.Add(camera.Project(Ground(pose.Position) + new Vector3(cosine * size * 1.05f, 0, sine * size)));
            }
        }
        else
        {
            foreach (var vertex in die.Solid.Vertices)
            {
                _outline.Add(camera.Project(Ground(pose.Position + Vector3.Transform(vertex * size, pose.Rotation))));
            }
        }

        using (context.PushOpacity(GroundOpacity / (1 + (Math.Max(0, pose.Position.Y - size) * Fading))))
        {
            context.DrawGeometry(ShadowBrush, null, new PolylineGeometry(Hull(_outline), true));
        }
    }

    private static Vector3 Ground(Vector3 point) =>
        point - (LightDirection * (Math.Max(point.Y, 0) / LightDirection.Y));

    /// <summary>Возвращает выпуклое очертание точек.</summary>
    private static List<Point> Hull(List<Point> points)
    {
        points.Sort(static (left, right) =>
            left.X != right.X ? left.X.CompareTo(right.X) : left.Y.CompareTo(right.Y));

        var hull = new List<Point>(points.Count);

        for (var pass = 0; pass < 2; pass++)
        {
            var start = hull.Count;

            foreach (var point in points)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], point) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
            points.Reverse();
        }

        return hull;

        static double Cross(Point origin, Point a, Point b) =>
            ((a.X - origin.X) * (b.Y - origin.Y)) - ((a.Y - origin.Y) * (b.X - origin.X));
    }

    private void DrawSolid(DrawingContext context, Camera camera, ThrownDie die, DiePose pose, float focus)
    {
        var solid = die.Solid;
        var size = solid.Material.Size;
        var faces = solid.Mesh.Faces;
        var visible = 0L;

        // Когда кубик лёг, остальные числа бледнеют и выпавшее видно сразу.
        var others = 1 - (0.6 * focus);

        for (var index = 0; index < faces.Count; index++)
        {
            var normal = Vector3.Transform(faces[index].Normal, pose.Rotation);
            var center = pose.Position + Vector3.Transform(faces[index].Center * size, pose.Rotation);
            var sight = Vector3.Normalize(camera.Position - center);

            // Тело выпуклое: видимые грани друг друга не закрывают.
            if (Vector3.Dot(normal, sight) <= 0)
            {
                continue;
            }

            visible |= 1L << index;

            var shape = new Point[faces[index].Vertices.Count];

            for (var corner = 0; corner < shape.Length; corner++)
            {
                shape[corner] = camera.Project(
                    pose.Position + Vector3.Transform(faces[index].Vertices[corner] * size, pose.Rotation));
            }

            var shade = ShadeOf(normal, sight);
            context.DrawGeometry(Shades[shade], Edges[shade], new PolylineGeometry(shape, true));
        }

        foreach (var spot in solid.Spots)
        {
            var isResult = spot.ValueFace == die.ResultFace;

            if ((visible & (1L << spot.Face)) != 0)
            {
                DrawLabel(
                    context,
                    camera,
                    pose,
                    die.TextOf(die.ValueOf(spot.ValueFace)),
                    spot.Position * size,
                    faces[spot.Face].Normal,
                    die.UpOf(spot),
                    spot.Height * size * (isResult ? 1 + (0.18f * focus) : 1),
                    isResult ? focus : 0,
                    isResult ? 1 : others);
            }
        }
    }

    /// <summary>
    /// Рисует шар: гладкое тело с бликом и мелкие числа. Когда шар остановился,
    /// выпавшее число вырастает, а соседние уступают ему место.
    /// </summary>
    private void DrawBall(DrawingContext context, Camera camera, ThrownDie die, DiePose pose, float focus)
    {
        const float SmallHeight = 0.17f;
        const float ResultHeight = 0.62f;
        const float Crowded = 0.55f;

        var solid = die.Solid;
        var size = solid.Material.Size;
        var radius = size * camera.ScaleAt(pose.Position);
        var faces = solid.Mesh.Faces;
        var result = faces[die.ResultFace].Normal;

        context.DrawEllipse(BallBrush, Edges[ShadeCount / 2], camera.Project(pose.Position), radius, radius);

        for (var index = 0; index < faces.Count; index++)
        {
            var isResult = index == die.ResultFace;

            if (die.ValueOf(index) == 0)
            {
                continue;
            }

            var normal = faces[index].Normal;
            var isNear = !isResult && Vector3.Dot(normal, result) > Crowded;

            // Верх выпавшего числа — от зрителя, у остальных — к полюсу шара.
            var up = isResult
                ? Vector3.Transform(-Vector3.UnitZ, Quaternion.Conjugate(die.PoseAt(double.MaxValue).Rotation))
                : MathF.Abs(normal.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitX;

            up = Vector3.Normalize(up - (normal * Vector3.Dot(up, normal)));

            DrawLabel(
                context,
                camera,
                pose,
                die.TextOf(die.ValueOf(index)),
                normal * size,
                normal,
                up,
                size * (isResult ? SmallHeight + ((ResultHeight - SmallHeight) * focus) : SmallHeight),
                isResult ? focus : 0,
                isNear ? 1 - focus : 1);
        }
    }

    /// <summary>Пишет число прямо на грани: оно наклоняется и сжимается вместе с ней.</summary>
    private void DrawLabel(
        DrawingContext context,
        Camera camera,
        DiePose pose,
        string label,
        Vector3 place,
        Vector3 normal,
        Vector3 up,
        float height,
        float highlight,
        double opacity)
    {
        const double Grazing = 0.12;
        const double Clear = 0.35;
        const double Widest = 1.75;

        var center = pose.Position + Vector3.Transform(place, pose.Rotation);
        var facing = Vector3.Dot(
            Vector3.Transform(normal, pose.Rotation),
            Vector3.Normalize(camera.Position - center));

        opacity *= Math.Clamp((facing - Grazing) / (Clear - Grazing), 0, 1);

        // На большой горсти грани мельче букв, но выпавшее число обязано читаться.
        height = Math.Max(height, SmallestResult * highlight / camera.ScaleAt(center));

        if (opacity <= 0 || height * camera.ScaleAt(center) < SmallestLabel)
        {
            return;
        }

        var text = Text(label);
        var unit = height / (LabelBaseSize * DigitHeight);

        // Длинное число сужается, чтобы не выйти за край грани.
        unit *= Math.Min(1, height * Widest / (text.Width * unit));

        var worldUp = Vector3.Transform(up, pose.Rotation);
        var worldRight = Vector3.Transform(Vector3.Cross(up, normal), pose.Rotation);
        var middle = camera.Project(center);
        var right = (camera.Project(center + (worldRight * height)) - middle) / height * unit;
        var down = (camera.Project(center - (worldUp * height)) - middle) / height * unit;

        using (context.PushTransform(
            Matrix.CreateTranslation(-text.Width / 2, -text.Height / 2)
            * new Matrix(right.X, right.Y, down.X, down.Y, middle.X, middle.Y)))
        using (context.PushOpacity(opacity))
        {
            if (highlight < 1)
            {
                context.DrawText(text, default);
            }

            if (highlight > 0)
            {
                // Выпавшее число проступает другим цветом и обводится, поэтому
                // заметно на кубике любого цвета.
                using (context.PushOpacity(highlight))
                {
                    context.DrawGeometry(ResultBrush, ResultPen, Outline(label));
                }
            }
        }
    }

    private void DrawHidden(DrawingContext context, Size size, int count)
    {
        const double TextSize = 13;
        const double Margin = 8;

        var text = new FormattedText(
            $"и ещё {count}",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this)),
            TextSize,
            Brushes.White);

        var place = new Point(size.Width - text.Width - (Margin * 2), size.Height - text.Height - Margin);

        using (context.PushOpacity(0.7))
        {
            context.DrawRectangle(
                ShadowBrush,
                null,
                new RoundedRect(new Rect(place, new Size(text.Width, text.Height)).Inflate(new Thickness(6, 2)), 6));
        }

        context.DrawText(text, place);
    }

    private static int ShadeOf(Vector3 normal, Vector3 sight)
    {
        const double Gloss = 0.5;
        const double Sharpness = 14;

        var light = Math.Max(0, Vector3.Dot(normal, LightDirection));
        var shine = Math.Max(0, Vector3.Dot(normal, Vector3.Normalize(LightDirection + sight)));
        var total = AmbientLight + ((1 - AmbientLight) * 0.75 * light) + (Gloss * Math.Pow(shine, Sharpness));

        return Math.Clamp((int)(total * ShadeCount), 0, ShadeCount - 1);
    }

    private ImmutableSolidColorBrush[] Shades => _shades ??=
        [.. Enumerable.Range(0, ShadeCount).Select(index => new ImmutableSolidColorBrush(Tint((index + 0.5) / ShadeCount)))];

    /// <summary>Рёбра светлее своей грани: так выглядит скруглённая кромка.</summary>
    private IPen[] Edges
    {
        get
        {
            const double Lift = 0.3;
            const double Thickness = 1.3;

            return _edges ??=
            [
                .. Enumerable.Range(0, ShadeCount).Select(index => new ImmutablePen(
                    new ImmutableSolidColorBrush(Tint(Math.Min(1.25, ((index + 0.5) / ShadeCount) + Lift))),
                    Thickness,
                    lineJoin: PenLineJoin.Round)),
            ];
        }
    }

    private IBrush BallBrush
    {
        get
        {
            var shine = new RelativePoint(0.38, 0.32, RelativeUnit.Relative);

            return _ball ??= new ImmutableRadialGradientBrush(
                [
                    new ImmutableGradientStop(0, Tint(1.35)),
                    new ImmutableGradientStop(0.35, Tint(0.9)),
                    new ImmutableGradientStop(0.8, Tint(0.4)),
                    new ImmutableGradientStop(1, Tint(0.05)),
                ],
                center: shine,
                gradientOrigin: shine,
                radiusX: new RelativeScalar(0.75, RelativeUnit.Relative),
                radiusY: new RelativeScalar(0.75, RelativeUnit.Relative));
        }
    }

    /// <summary>
    /// Возвращает цвет кубика при заданной освещённости: в тени он темнеет,
    /// на свету светлеет к белому, иначе в тёмной теме тело слилось бы с фоном.
    /// </summary>
    private Color Tint(double light)
    {
        var color = Paint;

        return Color.FromArgb(color.A, Blend(color.R, light), Blend(color.G, light), Blend(color.B, light));
    }

    private static byte Blend(byte channel, double light)
    {
        var shadow = channel * ShadowFactor;
        var highlight = channel + ((byte.MaxValue - channel) * HighlightMix);

        return (byte)Math.Clamp(shadow + ((highlight - shadow) * light), 0, byte.MaxValue);
    }

    private Geometry Outline(string label)
    {
        if (!_outlines.TryGetValue(label, out var outline))
        {
            outline = Text(label).BuildGeometry(default) ?? new PolylineGeometry();
            _outlines[label] = outline;
        }

        return outline;
    }

    private FormattedText Text(string label)
    {
        if (!_labels.TryGetValue(label, out var text))
        {
            text = new FormattedText(
                label,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold),
                LabelBaseSize,
                new ImmutableSolidColorBrush(ContrastColor(Paint)));

            _labels[label] = text;
        }

        return text;
    }

    /// <summary>
    /// Подбирает цвет выпавшего числа.
    ///
    /// Оттенок берётся противоположным оттенку кубика, а светлота — обратной его
    /// светлоте. Жёстко заданный цвет — например, золотой — потерялся бы на золотом
    /// кубике, который пользователь вправе создать; противоположный оттенок заметен
    /// на кубике любого цвета.
    /// </summary>
    /// <param name="color">Цвет кубика.</param>
    /// <returns>Цвет выпавшего числа.</returns>
    private static Color HighlightColor(Color color)
    {
        const double HalfCircle = 180;
        const double FullCircle = 360;
        const double DarkResult = 0.36;
        const double LightResult = 0.62;

        var source = color.ToHsl();

        if (source.S < ColorfulEnough)
        {
            return NeutralResultColor;
        }

        return new HslColor(
            1,
            (source.H + HalfCircle) % FullCircle,
            ResultSaturation,
            IsLight(color) ? DarkResult : LightResult).ToRgb();
    }

    /// <summary>
    /// Подбирает цвет числа, различимый на кубике.
    ///
    /// Пользователь волен создать и почти чёрный, и ярко-жёлтый кубик, поэтому цвет
    /// числа не задан заранее, а выбирается по яркости самого кубика.
    /// </summary>
    /// <param name="color">Цвет кубика.</param>
    /// <returns>Цвет числа.</returns>
    private static Color ContrastColor(Color color) =>
        IsLight(color) ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Colors.White;

    /// <summary>
    /// Проверяет, светлым ли выглядит цвет.
    ///
    /// Светлота из модели HSL для этого не годится: насыщенный синий получает
    /// в ней половину шкалы, хотя глазу кажется тёмным. Коэффициенты ниже
    /// соответствуют восприятию: зелёный кажется светлее синего той же величины.
    /// </summary>
    /// <param name="color">Проверяемый цвет.</param>
    /// <returns><see langword="true"/> для светлого цвета.</returns>
    private static bool IsLight(Color color)
    {
        const double RedWeight = 0.299;
        const double GreenWeight = 0.587;
        const double BlueWeight = 0.114;
        const double LightThreshold = 140;

        return (color.R * RedWeight) + (color.G * GreenWeight) + (color.B * BlueWeight) > LightThreshold;
    }

    /// <summary>Камера над столом.</summary>
    /// <param name="Target">Точка, на которую она смотрит.</param>
    /// <param name="Distance">Расстояние до этой точки.</param>
    /// <param name="Focal">Увеличение.</param>
    /// <param name="Middle">Середина изображения.</param>
    private readonly record struct Camera(Vector3 Target, float Distance, float Focal, Point Middle)
    {
        /// <summary>Место камеры.</summary>
        public Vector3 Position => Target - (Forward * Distance);

        /// <summary>Ставит камеру как можно ближе, но так, чтобы все точки были видны.</summary>
        public static Camera Fit(Size size, Vector3 target, IReadOnlyList<Vector3> points, float largest)
        {
            const float Zoom = 2.6f;
            var focal = (float)size.Height * Zoom;
            var distance = largest > 0 ? Zoom / largest : 0;

            foreach (var point in points)
            {
                var offset = point - target;
                var needed = MathF.Max(
                    MathF.Abs(offset.X) * focal / (float)(size.Width / 2),
                    MathF.Abs(Vector3.Dot(offset, CameraUp)) * focal / (float)(size.Height / 2));

                distance = MathF.Max(distance, needed - Vector3.Dot(offset, Forward));
            }

            return new Camera(target, distance, focal, new Point(size.Width / 2, size.Height / 2));
        }

        /// <summary>Возвращает промежуточное положение камеры.</summary>
        public static Camera Between(Camera from, Camera to, float part) => to with
        {
            Target = Vector3.Lerp(from.Target, to.Target, part),
            Distance = from.Distance + ((to.Distance - from.Distance) * part),
        };

        /// <summary>Возвращает удаление точки от камеры.</summary>
        public float DepthOf(Vector3 point) => Math.Max(0.1f, Distance + Vector3.Dot(point - Target, Forward));

        /// <summary>Возвращает число точек экрана в единице длины.</summary>
        public float ScaleAt(Vector3 point) => Focal / DepthOf(point);

        /// <summary>Переводит точку пространства в точку экрана.</summary>
        public Point Project(Vector3 point)
        {
            var offset = point - Target;
            var scale = ScaleAt(point);

            return new Point(
                Middle.X + (offset.X * scale),
                Middle.Y - (Vector3.Dot(offset, CameraUp) * scale));
        }
    }
}
