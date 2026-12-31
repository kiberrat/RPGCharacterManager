using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.UI.Themes;

namespace RPGCharacterManager.UI.Controls;

/// <summary>
/// Рисунок фона выбранного дизайна: трещины лавы, доски таверны, ели, льдины.
///
/// Рисунок неподвижен и хранится готовой картинкой: поверх него движется
/// <see cref="DesignMotion"/>, и собирать доски и камни заново на каждом кадре
/// было бы расточительно. Цвета намеренно приглушены, потому что часть текста
/// лежит прямо на фоне. Стандартное оформление не рисует ничего.
/// </summary>
public sealed class DesignBackdrop : Control
{
    /// <summary>Дизайн, рисунок которого показывается.</summary>
    public static readonly StyledProperty<AppDesign> DesignProperty =
        AvaloniaProperty.Register<DesignBackdrop, AppDesign>(nameof(Design));

    /// <summary>Масштаб рисунка: для карточки выбора он уменьшен.</summary>
    public static readonly StyledProperty<double> PatternScaleProperty =
        AvaloniaProperty.Register<DesignBackdrop, double>(nameof(PatternScale), 1.0);

    private readonly List<Shape> _shapes = [];
    private RenderTargetBitmap? _picture;
    private (Size Size, double Scale, double Density, AppDesign Design) _built;

    static DesignBackdrop()
    {
        AffectsRender<DesignBackdrop>(DesignProperty, PatternScaleProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<DesignBackdrop>(false);
        ClipToBoundsProperty.OverrideDefaultValue<DesignBackdrop>(true);
    }

    /// <summary>Дизайн, рисунок которого показывается.</summary>
    public AppDesign Design
    {
        get => GetValue(DesignProperty);
        set => SetValue(DesignProperty, value);
    }

    /// <summary>Масштаб рисунка.</summary>
    public double PatternScale
    {
        get => GetValue(PatternScaleProperty);
        set => SetValue(PatternScaleProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (DesignPalettes.Find(Design) is not { } palette || Bounds.Width < 1 || Bounds.Height < 1)
        {
            return;
        }

        var density = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var wanted = (Bounds.Size, Math.Max(0.05, PatternScale), density, Design);

        if (_picture is null || _built != wanted)
        {
            _picture?.Dispose();
            _picture = Paint(palette, Bounds.Size, wanted.Item2, density);
            _built = wanted;
        }

        context.DrawImage(_picture, new Rect(_picture.Size), new Rect(Bounds.Size));
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _picture?.Dispose();
        _picture = null;
    }

    private RenderTargetBitmap Paint(DesignPalette palette, Size bounds, double scale, double density)
    {
        var size = new Size(bounds.Width / scale, bounds.Height / scale);
        Build(palette, size.Width, size.Height);

        // Плотность экрана учтена масштабом рисования: сама картинка меряется точками.
        var picture = new RenderTargetBitmap(PixelSize.FromSize(bounds, density));

        using (var context = picture.CreateDrawingContext())
        using (context.PushTransform(Matrix.CreateScale(scale * density, scale * density)))
        {
            context.FillRectangle(new ImmutableSolidColorBrush(palette.Window), new Rect(size));

            foreach (var shape in _shapes)
            {
                context.DrawGeometry(shape.Fill, shape.Stroke, shape.Geometry);
            }
        }

        // Фигуры больше не нужны: они уже на картинке.
        _shapes.Clear();

        return picture;
    }

    private void Build(DesignPalette palette, double width, double height)
    {
        // Постоянное зерно: рисунок одинаков при каждом запуске и не «прыгает» при перерисовке.
        var random = new Random((int)palette.Design * 7919);

        switch (palette.Design)
        {
            case AppDesign.Lava:
                BuildLava(random, width, height);
                break;
            case AppDesign.Tavern:
                BuildTavern(random, width, height);
                break;
            case AppDesign.ElvenForest:
                BuildForest(random, width, height);
                break;
            case AppDesign.IceFortress:
                BuildIce(random, width, height);
                break;
            case AppDesign.Dungeon:
                BuildDungeon(random, width, height);
                break;
            case AppDesign.OldParchment:
                BuildParchment(random, width, height);
                break;
            case AppDesign.Necromancer:
                BuildNecromancer(random, width, height);
                break;
            case AppDesign.StarMagic:
                BuildStars(random, width, height);
                break;
        }
    }

    // Зарево над чёрными скалами; сам расплав движется поверх.
    private void BuildLava(Random random, double width, double height)
    {
        Rise(width, height, 0.6, "#FF4A0C", 0.36);
        Ridge(random, width, height, height * 0.21, 92, "#3A0F06", 0.9);
        Ridge(random, width, height, height * 0.12, 64, "#120604", 1);
    }

    // Зубчатая гряда скал вдоль нижнего края.
    private void Ridge(Random random, double width, double height, double level, double step, string color, double opacity)
    {
        List<Point> points = [new(0, height)];

        for (var x = -step / 2; x < width + step; x += step * (0.5 + (random.NextDouble() * 0.6)))
        {
            points.Add(new Point(x, height - (level * (0.35 + (random.NextDouble() * 0.25)))));
            points.Add(new Point(x + (step * 0.25), height - (level * (0.7 + (random.NextDouble() * 0.5)))));
        }

        points.Add(new Point(width + step, height));
        Add(Polygon([.. points]), Solid(color, opacity));
    }

    // Дощатая стена и тёплый свет фонарей под потолком.
    private void BuildTavern(Random random, double width, double height)
    {
        const double plank = 92;

        for (var y = 0.0; y < height; y += plank)
        {
            if (random.Next(2) == 0)
            {
                Add(new RectangleGeometry(new Rect(0, y, width, plank)), Solid("#000000", 0.10));
            }

            var grain = new List<Point[]>();

            for (var line = 0; line < 4; line++)
            {
                var level = y + 14 + (line * 19) + (random.NextDouble() * 8);
                var phase = random.NextDouble() * 6;
                var points = new List<Point>();

                for (var x = -20.0; x <= width + 40; x += 40)
                {
                    points.Add(new Point(x, level + (Math.Sin((x / 170) + phase) * 4)));
                }

                grain.Add([.. points]);
            }

            Add(Lines(grain), stroke: Line("#E0A030", 0.045, 1.4));
            Add(Lines([[new Point(0, y), new Point(width, y)]]), stroke: Line("#0A0603", 0.75, 3));
            Add(Lines([[new Point(0, y + 2.5), new Point(width, y + 2.5)]]), stroke: Line("#F2C879", 0.07, 1));

            for (var x = random.NextDouble() * 500; x < width; x += 380 + (random.NextDouble() * 300))
            {
                Add(Lines([[new Point(x, y), new Point(x, y + plank)]]), stroke: Line("#0A0603", 0.65, 2.4));
                Dot(x - 10, y + 16, 2.4, "#0A0603", 0.8);
                Dot(x + 10, y + 16, 2.4, "#0A0603", 0.8);
                Dot(x - 10, y + plank - 14, 2.4, "#0A0603", 0.8);
                Dot(x + 10, y + plank - 14, 2.4, "#0A0603", 0.8);
            }
        }
    }

    // Три ряда елей в тумане, луна и светлячки.
    private void BuildForest(Random random, double width, double height)
    {
        Glow(width * 0.8, height * 0.08, Math.Max(width, height) * 0.42, "#BFE8C8", 0.15);
        Dot(width * 0.8, height * 0.1, 30, "#E6F5DC", 0.13);

        Trees(random, width, height, height * 0.34, 62, "#1B3B2B", 0.55);
        Trees(random, width, height, height * 0.25, 78, "#14301F", 0.85);
        Trees(random, width, height, height * 0.15, 96, "#07120C", 0.95);
    }

    // Гранёные льдины растут из нижних углов, сверху падает снег.
    private void BuildIce(Random random, double width, double height)
    {
        Glow(width * 0.5, 0, Math.Max(width, height) * 0.6, "#FFFFFF", 0.8);

        for (var x = -30.0; x < width + 40; x += 44 + (random.NextDouble() * 38))
        {
            // К краям льдины выше: середина остаётся свободной для содержимого.
            var edge = Math.Pow(Math.Abs((x / width * 2) - 1), 1.6);
            var top = height - (height * (0.05 + (edge * 0.34)) * (0.65 + (random.NextDouble() * 0.5)));
            var half = 24 + (random.NextDouble() * 24);
            var tip = x + ((random.NextDouble() - 0.5) * 46);
            var shoulder = top + ((height - top) * 0.28);

            Add(Polygon(new(tip, top), new(x - half, shoulder), new(x - (half * 0.8), height), new(x, height)), Solid("#8CC4E2", 0.34));
            Add(Polygon(new(tip, top), new(x + half, shoulder), new(x + (half * 0.8), height), new(x, height)), Solid("#5FA6CE", 0.34));
            Add(Lines([[new Point(tip, top), new Point(x, height)]]), stroke: Line("#FFFFFF", 0.7, 1.4));
        }
    }

    // Каменная кладка, освещённая двумя факелами.
    private void BuildDungeon(Random random, double width, double height)
    {
        const double rowHeight = 58;
        var joints = new List<Point[]>();

        for (var (y, row) = (0.0, 0); y < height; y += rowHeight, row++)
        {
            joints.Add([new Point(0, y), new Point(width, y)]);

            for (var x = row % 2 == 0 ? -10.0 : -70.0; x < width;)
            {
                var brick = 108 + (random.NextDouble() * 46);
                var tone = random.NextDouble();
                Add(
                    new RectangleGeometry(new Rect(x, y, brick, rowHeight)),
                    Solid(tone < 0.5 ? "#000000" : "#C8D2DA", tone < 0.5 ? tone * 0.34 : (tone - 0.5) * 0.09));
                x += brick;
                joints.Add([new Point(x, y), new Point(x, y + rowHeight)]);
            }
        }

        var mortar = Lines(joints);
        Add(mortar, stroke: Line("#050506", 0.7, 3.4));
    }

    // Старая карта: потемневшие края, горы, пунктир пути и роза ветров.
    private void BuildParchment(Random random, double width, double height)
    {
        Add(
            new RectangleGeometry(new Rect(0, 0, width, height)),
            new ImmutableRadialGradientBrush(
                [
                    new ImmutableGradientStop(0.55, Color.Parse("#00A67C3C")),
                    new ImmutableGradientStop(1, Color.Parse("#5C8A5F28")),
                ],
                radiusX: new RelativeScalar(0.75, RelativeUnit.Relative),
                radiusY: new RelativeScalar(0.75, RelativeUnit.Relative)));

        for (var i = 0; i < 9; i++)
        {
            Glow(random.NextDouble() * width, random.NextDouble() * height, 60 + (random.NextDouble() * 130), "#A67C3C", 0.13);
        }

        const string ink = "#6B4A22";
        var mountains = new List<Point[]>();

        for (var i = 0; i < 9; i++)
        {
            var x = (width * 0.03) + (i * 44) + (random.NextDouble() * 16);
            var y = height - 34 - (random.NextDouble() * 44);
            var peak = 24 + (random.NextDouble() * 22);
            mountains.Add([new(x - peak, y), new(x, y - (peak * 1.25)), new(x + peak, y)]);
            mountains.Add([new(x, y - (peak * 1.25)), new(x + (peak * 0.15), y - (peak * 0.7)), new(x - (peak * 0.1), y - (peak * 0.3))]);
        }

        Add(Lines(mountains), stroke: Line(ink, 0.34, 1.7));

        Compass(width - 118, height - 118, 78, ink);
    }

    // Надгробия в зелёном тумане и магический круг над ними.
    private void BuildNecromancer(Random random, double width, double height)
    {
        Rise(width, height, 0.42, "#2FBF6A", 0.24);

        var stones = new List<Geometry>();

        for (var x = 26.0; x < width; x += 120 + (random.NextDouble() * 120))
        {
            var stoneHeight = 40 + (random.NextDouble() * 40);
            var y = height - stoneHeight;

            if (random.Next(3) == 0)
            {
                stones.Add(new RectangleGeometry(new Rect(x + 16, y - 10, 9, stoneHeight + 10)));
                stones.Add(new RectangleGeometry(new Rect(x + 3, y + 5, 35, 9)));
            }
            else
            {
                stones.Add(new RectangleGeometry(new Rect(x, y, 42, stoneHeight + 30), 20, 20));
            }
        }

        foreach (var stone in stones)
        {
            Add(stone, Solid("#07050C", 0.92));
        }

        Add(Wave(width, height, 15, 6, 130), Solid("#07050C", 0.95));
    }

    // Туманности, созвездия и полумесяц.
    private void BuildStars(Random random, double width, double height)
    {
        var span = Math.Max(width, height);
        Glow(width * 0.16, height * 0.9, span * 0.42, "#7A3FD0", 0.32);
        Glow(width * 0.9, height * 0.2, span * 0.40, "#2F6FE0", 0.28);
        Glow(width * 0.62, height, span * 0.26, "#D04FA8", 0.18);

        for (var i = 0; i < 190; i++)
        {
            Dot(random.NextDouble() * width, random.NextDouble() * height, 0.5 + (random.NextDouble() * 1.1), "#FFFFFF", 0.2 + (random.NextDouble() * 0.5));
        }

        Constellation(width * 0.04, height * 0.72, [new(0, 60), new(70, 20), new(130, 58), new(205, 40), new(236, 108), new(160, 128), new(130, 58)]);
        Constellation(width * 0.42, height - 90, [new(0, 40), new(64, 10), new(120, 46), new(196, 22)]);

        var moon = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new EllipseGeometry(new Rect(34, height * 0.2, 60, 60)),
            new EllipseGeometry(new Rect(54, (height * 0.2) - 10, 56, 56)));
        Add(moon, Solid("#F3E6B8", 0.7));
    }

    private void Constellation(double x, double y, Point[] offsets)
    {
        Point[] points = [.. offsets.Select(point => new Point(x + point.X, y + point.Y))];
        Add(Lines([points]), stroke: Line("#C9BEFF", 0.32, 1.2));

        foreach (var point in points)
        {
            Dot(point.X, point.Y, 7, "#C9BEFF", 0.12);
            Dot(point.X, point.Y, 2.4, "#FFFFFF", 0.8);
        }
    }

    private void Trees(Random random, double width, double height, double treeHeight, double step, string color, double opacity)
    {
        var geometry = new StreamGeometry();

        using (var draw = geometry.Open())
        {
            for (var x = -step / 2; x < width + step; x += step * (0.55 + (random.NextDouble() * 0.5)))
            {
                var tall = treeHeight * (0.7 + (random.NextDouble() * 0.55));
                var half = tall * 0.24;

                for (var tier = 0; tier < 4; tier++)
                {
                    var top = height - tall + (tall * 0.2 * tier);
                    var spread = half * (0.4 + (tier * 0.22));
                    draw.BeginFigure(new Point(x, top), true);
                    draw.LineTo(new Point(x + spread, top + (tall * 0.34)));
                    draw.LineTo(new Point(x - spread, top + (tall * 0.34)));
                    draw.EndFigure(true);
                }

                draw.BeginFigure(new Point(x - 3, height - (tall * 0.15)), true);
                draw.LineTo(new Point(x + 3, height - (tall * 0.15)));
                draw.LineTo(new Point(x + 3, height));
                draw.LineTo(new Point(x - 3, height));
                draw.EndFigure(true);
            }

            draw.SetFillRule(FillRule.NonZero);
        }

        Add(geometry, Solid(color, opacity));
    }

    internal static StreamGeometry Flame(double x, double y, double half, double tall, double lean)
    {
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();
        var tip = new Point(x + lean, y - tall);
        draw.BeginFigure(tip, true);
        draw.CubicBezierTo(new Point(x + (half * 0.4), y - (tall * 0.6)), new Point(x + (half * 1.5), y - (tall * 0.3)), new Point(x, y + 4));
        draw.CubicBezierTo(new Point(x - (half * 1.5), y - (tall * 0.3)), new Point(x - (half * 0.4), y - (tall * 0.6)), tip);
        draw.EndFigure(true);
        return geometry;
    }

    private void Compass(double x, double y, double radius, string ink)
    {
        Ring(x, y, radius, ink, 0.4, 1.6);
        Ring(x, y, radius * 0.86, ink, 0.3, 1);

        for (var i = 0; i < 8; i++)
        {
            var length = i % 2 == 0 ? radius * 1.12 : radius * 0.62;
            var tip = Polar(x, y, length, i * 45);
            Add(Polygon(new(x, y), Polar(x, y, radius * 0.18, (i * 45) - 45), tip), Solid(ink, 0.42));
            Add(Polygon(new(x, y), Polar(x, y, radius * 0.18, (i * 45) + 45), tip), Solid(ink, 0.18));
        }
    }

    internal static Point Polar(double x, double y, double radius, double degrees)
    {
        var angle = (degrees - 90) * Math.PI / 180;
        return new Point(x + (Math.Cos(angle) * radius), y + (Math.Sin(angle) * radius));
    }

    // Полоса с волнистым верхом у нижнего края.
    internal static StreamGeometry Wave(
        double width, double height, double level, double swing, double period, double phase = 0)
    {
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();
        draw.BeginFigure(new Point(0, height), true);

        for (var x = 0.0; x <= width + 12; x += 12)
        {
            draw.LineTo(new Point(x, height - level + (Math.Sin((x / period * 2.1) + phase) * swing) + (Math.Sin((x / period * 5.3) - (phase * 1.7)) * swing * 0.4)));
        }

        draw.LineTo(new Point(width + 12, height));
        draw.EndFigure(true);
        return geometry;
    }

    internal static StreamGeometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();
        draw.BeginFigure(points[0], true);

        foreach (var point in points.Skip(1))
        {
            draw.LineTo(point);
        }

        draw.EndFigure(true);
        return geometry;
    }

    internal static StreamGeometry Lines(IEnumerable<Point[]> lines)
    {
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();

        foreach (var line in lines)
        {
            draw.BeginFigure(line[0], false);

            foreach (var point in line.Skip(1))
            {
                draw.LineTo(point);
            }

            draw.EndFigure(false);
        }

        return geometry;
    }

    private void Ring(double x, double y, double radius, string color, double opacity, double thickness) =>
        Add(new EllipseGeometry(new Rect(x - radius, y - radius, radius * 2, radius * 2)), stroke: Line(color, opacity, thickness));

    private void Dot(double x, double y, double radius, string color, double opacity) =>
        Add(new EllipseGeometry(new Rect(x - radius, y - radius, radius * 2, radius * 2)), Solid(color, opacity));

    private void Glow(double x, double y, double radius, string color, double opacity) =>
        Add(new EllipseGeometry(new Rect(x - radius, y - radius, radius * 2, radius * 2)), GlowBrush(color, opacity));

    internal static ImmutableRadialGradientBrush GlowBrush(string color, double opacity)
    {
        var center = Color.Parse(color);
        return new ImmutableRadialGradientBrush(
            [
                new ImmutableGradientStop(0, Fade(center, opacity)),
                new ImmutableGradientStop(0.5, Fade(center, opacity * 0.38)),
                new ImmutableGradientStop(1, Fade(center, 0)),
            ],
            radiusX: RelativeScalar.Middle);
    }

    // Свечение, поднимающееся от нижнего края на указанную долю высоты.
    private void Rise(double width, double height, double part, string color, double opacity)
    {
        var tone = Color.Parse(color);
        Add(
            new RectangleGeometry(new Rect(0, height * (1 - part), width, height * part)),
            new ImmutableLinearGradientBrush(
                [
                    new ImmutableGradientStop(0, Fade(tone, 0)),
                    new ImmutableGradientStop(0.6, Fade(tone, opacity * 0.3)),
                    new ImmutableGradientStop(1, Fade(tone, opacity)),
                ],
                startPoint: new RelativePoint(0, 0, RelativeUnit.Relative),
                endPoint: new RelativePoint(0, 1, RelativeUnit.Relative)));
    }

    private void Add(Geometry geometry, IImmutableBrush? fill = null, IPen? stroke = null) =>
        _shapes.Add(new Shape(geometry, fill, stroke));

    private static Color Fade(Color color, double opacity) =>
        Color.FromArgb((byte)(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B);

    internal static ImmutableSolidColorBrush Solid(string color, double opacity) => new(Color.Parse(color), opacity);

    internal static ImmutablePen Line(string color, double opacity, double thickness) =>
        new(Solid(color, opacity), thickness, null, PenLineCap.Round, PenLineJoin.Round);

    private readonly record struct Shape(Geometry Geometry, IImmutableBrush? Fill, IPen? Stroke);
}
