using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using RPGCharacterManager.Core.Models.Settings;
using static RPGCharacterManager.UI.Controls.DesignBackdrop;

namespace RPGCharacterManager.UI.Controls;

/// <summary>
/// Подвижная часть фона: искры лавы, огонь факелов, снег, светлячки.
///
/// Положение каждой частицы вычисляется из времени, поэтому хранить и обновлять
/// состояние не нужно, а без анимации показывается просто один её кадр.
/// Движение останавливается, когда окно свёрнуто или неактивно: пока человек
/// занят другой программой, приложение не тратит на фон ни кадра.
/// </summary>
public sealed partial class DesignMotion : Control
{
    /// <summary>Дизайн, движение которого показывается.</summary>
    public static readonly StyledProperty<AppDesign> DesignProperty =
        AvaloniaProperty.Register<DesignMotion, AppDesign>(nameof(Design));

    /// <summary>Масштаб рисунка: для карточки выбора он уменьшен.</summary>
    public static readonly StyledProperty<double> PatternScaleProperty =
        AvaloniaProperty.Register<DesignMotion, double>(nameof(PatternScale), 1.0);

    /// <summary>Движется ли фон. Выключенный показывает неподвижный кадр.</summary>
    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<DesignMotion, bool>(nameof(IsAnimated));

    /// <summary>Кадр, который видно без анимации: частицы уже разошлись по окну.</summary>
    private const double StillTime = 40;

    /// <summary>Движения медленные, и двадцати пяти кадров в секунду им достаточно.</summary>
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(40);

    private readonly DispatcherTimer _timer;
    private readonly Particle[] _particles = CreateParticles(64);
    private Window? _window;
    private double _time = StillTime;

    static DesignMotion()
    {
        AffectsRender<DesignMotion>(DesignProperty, PatternScaleProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<DesignMotion>(false);
        ClipToBoundsProperty.OverrideDefaultValue<DesignMotion>(true);
    }

    /// <summary>Создаёт неподвижный фон; таймер включается вместе с анимацией.</summary>
    public DesignMotion()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FrameInterval };
        _timer.Tick += (_, _) =>
        {
            // Шаг постоянный: после паузы движение продолжается с того же места, без скачка.
            _time += FrameInterval.TotalSeconds;
            InvalidateVisual();
        };
    }

    /// <summary>Дизайн, движение которого показывается.</summary>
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

    /// <summary>Движется ли фон.</summary>
    public bool IsAnimated
    {
        get => GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    /// <summary>
    /// Решает, нужны ли сейчас кадры.
    /// </summary>
    /// <param name="design">Выбранный дизайн.</param>
    /// <param name="isAnimated">Анимация разрешена в настройках.</param>
    /// <param name="isActive">Окно активно.</param>
    /// <param name="state">Состояние окна.</param>
    /// <returns><see langword="true"/>, если фон должен двигаться.</returns>
    public static bool ShouldRun(AppDesign design, bool isAnimated, bool isActive, WindowState state) =>
        isAnimated && design != AppDesign.Standard && isActive && state != WindowState.Minimized;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;

        if (_window is not null)
        {
            _window.PropertyChanged += OnWindowPropertyChanged;
        }

        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (_window is not null)
        {
            _window.PropertyChanged -= OnWindowPropertyChanged;
            _window = null;
        }

        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DesignProperty || change.Property == IsAnimatedProperty)
        {
            UpdateTimer();
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == WindowBase.IsActiveProperty || change.Property == Window.WindowStateProperty)
        {
            UpdateTimer();
        }
    }

    private void UpdateTimer() => _timer.IsEnabled =
        _window is not null && ShouldRun(Design, IsAnimated, _window.IsActive, _window.WindowState);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (Design == AppDesign.Standard || Bounds.Width < 1 || Bounds.Height < 1)
        {
            return;
        }

        var scale = Math.Max(0.05, PatternScale);

        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            Draw(context, Bounds.Width / scale, Bounds.Height / scale);
        }
    }

    private void Draw(DrawingContext context, double width, double height)
    {
        switch (Design)
        {
            case AppDesign.Lava:
                DrawLava(context, width, height);
                break;
            case AppDesign.Tavern:
                DrawTavern(context, width, height);
                break;
            case AppDesign.ElvenForest:
                DrawForest(context, width, height);
                break;
            case AppDesign.IceFortress:
                DrawIce(context, width, height);
                break;
            case AppDesign.Dungeon:
                DrawDungeon(context, width, height);
                break;
            case AppDesign.OldParchment:
                DrawParchment(context, width, height);
                break;
            case AppDesign.Necromancer:
                DrawNecromancer(context, width, height);
                break;
            case AppDesign.StarMagic:
                DrawStars(context, width, height);
                break;
        }
    }

    // Расплав дышит жаром и колышется, искры поднимаются и гаснут.
    private void DrawLava(DrawingContext context, double width, double height)
    {
        var heat = 0.5 + (0.5 * Math.Sin(_time * 0.8));
        context.DrawGeometry(Solid("#FF4A0C", 0.05 + (heat * 0.07)), null, Wave(width, height, 54, 9, 150, _time * 0.35));
        context.DrawGeometry(Solid("#FF6A1A", 0.55), null, Wave(width, height, 8, 3, 90, _time * 0.7));
        context.DrawGeometry(Solid("#FFC45A", 0.65 + (heat * 0.2)), null, Wave(width, height, 4, 2, 60, -_time * 0.9));

        foreach (var p in _particles.AsSpan(0, 44))
        {
            var life = Fraction((_time * (0.035 + (p.Speed * 0.05))) + p.Phase);
            var x = (p.X * width) + (Math.Sin((_time * 0.7) + (p.Phase * 20)) * 14);
            var y = height * (1 - (life * (0.35 + (p.Y * 0.5))));
            Dot(context, x, y, 0.8 + (p.Size * 1.8), "#FFA24A", (1 - life) * (0.35 + (p.Size * 0.45)));
        }

        DrawLavaFalls(context, width, height);
    }

    // Фонари чуть мерцают, в их свете плавает пыль.
    private void DrawTavern(DrawingContext context, double width, double height)
    {
        var span = Math.Max(width, height);
        Glow(context, width * 0.12, 0, span * 0.34, "#FFB84D", 0.19 * Flicker(1.7, 0.10));

        foreach (var p in _particles.AsSpan(0, 30))
        {
            var x = Fraction(p.X + (_time * 0.004 * (p.Speed - 0.5))) * width;
            var y = Fraction(p.Y + (_time * 0.006 * (0.3 + p.Speed))) * height;
            var shine = 0.5 + (0.5 * Math.Sin((_time * 0.6) + (p.Phase * 30)));
            Dot(context, x, y, 0.8 + p.Size, "#FFE0A0", 0.05 + (shine * 0.22));
        }

        DrawTavernTable(context, width, height);
    }

    // Светлячки блуждают и вспыхивают, изредка падает лист.
    private void DrawForest(DrawingContext context, double width, double height)
    {
        foreach (var p in _particles.AsSpan(0, 34))
        {
            var x = (p.X * width) + (Math.Sin((_time * 0.23 * (0.5 + p.Speed)) + (p.Phase * 40)) * 46);
            var y = (height * (0.45 + (p.Y * 0.5))) + (Math.Cos((_time * 0.31 * (0.5 + p.Speed)) + (p.Phase * 25)) * 26);
            var light = Math.Pow(0.5 + (0.5 * Math.Sin((_time * (0.7 + p.Speed)) + (p.Phase * 50))), 2);
            Dot(context, x, y, 7, "#D8F27A", light * 0.13);
            Dot(context, x, y, 1.8, "#E8FF9A", 0.1 + (light * 0.75));
        }

        foreach (var p in _particles.AsSpan(40, 7))
        {
            var fall = Fraction((_time * (0.012 + (p.Speed * 0.012))) + p.Phase);
            var x = (p.X * width) + (Math.Sin((_time * 0.5) + (p.Phase * 9)) * 50);

            using (context.PushTransform(
                Matrix.CreateRotation((_time * 0.6) + (p.Phase * 9)) * Matrix.CreateTranslation(x, fall * height)))
            {
                context.DrawEllipse(Solid("#A9C95A", 0.34 * Math.Sin(fall * Math.PI)), null, new Point(0, 0), 7, 3);
            }
        }

        DrawOwl(context, width, height);
    }

    // Снег падает и медленно поворачивается, на льдинах вспыхивают блики.
    private void DrawIce(DrawingContext context, double width, double height)
    {
        DrawIceCastle(context, width, height);

        var pen = Line("#4F98C4", 0.32, 1.1);

        foreach (var p in _particles.AsSpan(0, 40))
        {
            var fall = Fraction((_time * (0.012 + (p.Speed * 0.02))) + p.Phase);
            var x = (p.X * width) + (Math.Sin((_time * 0.35) + (p.Phase * 30)) * 24);
            var size = 3.5 + (p.Size * 8);

            using (context.PushTransform(
                Matrix.CreateScale(size, size)
                * Matrix.CreateRotation((_time * 0.2 * (p.Speed - 0.5)) + p.Phase)
                * Matrix.CreateTranslation(x, (fall * (height + 30)) - 15)))
            {
                context.DrawGeometry(null, new ImmutablePen(pen.Brush as IImmutableBrush, 1.1 / size), SnowflakeShape.Value);
            }
        }

        foreach (var p in _particles.AsSpan(44, 10))
        {
            var shine = Math.Pow(Math.Max(0, Math.Sin((_time * 0.7) + (p.Phase * 40))), 14);
            var x = p.X < 0.5 ? p.X * 0.36 * width : width * (1 - ((1 - p.X) * 0.36));
            Sparkle(context, x, height * (0.8 + (p.Y * 0.18)), 5 + (p.Size * 8), "#FFFFFF", shine);
        }
    }

    // Пламя факелов дрожит, свет на стенах вздрагивает вместе с ним.
    private void DrawDungeon(DrawingContext context, double width, double height)
    {
        var span = Math.Max(width, height);
        var y = height * 0.42;

        for (var side = 0; side < 2; side++)
        {
            var seed = 1.3 + (side * 4.1);
            var x = side == 0 ? (width * 0.012) + 8 : (width * 0.988) - 8;
            var light = Flicker(seed, 0.22);
            Glow(context, x, y, span * 0.31, "#FF9A3D", 0.21 * light);
            context.DrawGeometry(Solid("#5A3A1E", 1), null, Polygon(new(x - 5, y), new(x + 5, y), new(x + 2.5, y + 46), new(x - 2.5, y + 46)));

            var lean = Math.Sin((_time * 3.1) + seed) * 4;
            context.DrawGeometry(Solid("#FF8A2A", 0.9), null, Flame(x, y, 11, 34 * light, lean));
            context.DrawGeometry(Solid("#FFE08A", 0.95), null, Flame(x, y, 6, 20 * light, lean * 0.6));

            foreach (var p in _particles.AsSpan(side * 8, 8))
            {
                var life = Fraction((_time * (0.18 + (p.Speed * 0.16))) + p.Phase);
                Dot(context, x + ((p.X - 0.5) * 34 * life) + lean, y - 26 - (life * 90), 1.3, "#FFB45A", (1 - life) * 0.8);
            }
        }

        DrawDungeonDwellers(context, width, height);
    }

    // Самое тихое движение: перо ведёт путь по карте, стрелка компаса чуть покачивается.
    private void DrawParchment(DrawingContext context, double width, double height)
    {
        DrawQuill(context, width, height);

        var (x, y) = (width - 118, height - 118);
        var angle = 24 + (Math.Sin(_time * 0.55) * 7) + (Math.Sin(_time * 1.3) * 2.5);
        context.DrawGeometry(Solid("#8C2F1E", 0.75), null, Polygon(Polar(x, y, 52, angle), Polar(x, y, 5, angle + 90), Polar(x, y, 5, angle - 90)));
        context.DrawGeometry(Solid("#33230F", 0.55), null, Polygon(Polar(x, y, 52, angle + 180), Polar(x, y, 5, angle + 90), Polar(x, y, 5, angle - 90)));
    }

    // Магический круг вращается, туман стелется, вверх уходят огоньки душ.
    private void DrawNecromancer(DrawingContext context, double width, double height)
    {
        const string ghost = "#5FE08A";
        var radius = Math.Min(230, height * 0.36);
        var (x, y) = (width - 190, height * 0.62);
        var pulse = 0.14 + (0.05 * Math.Sin(_time * 0.7));

        Glow(context, x, y, radius * 1.3, ghost, pulse * 0.6);
        Ring(context, x, y, radius, ghost, pulse, 2.4);
        Ring(context, x, y, radius * 0.86, ghost, pulse, 1.4);
        Ring(context, x, y, radius * 0.44, ghost, pulse, 1.4);

        using (context.PushTransform(Matrix.CreateScale(radius, radius) * Matrix.CreateRotation(_time * 0.06) * Matrix.CreateTranslation(x, y)))
        {
            context.DrawGeometry(null, Line(ghost, pulse, 1.8 / radius), StarShape.Value);
        }

        using (context.PushTransform(Matrix.CreateScale(radius, radius) * Matrix.CreateRotation(-_time * 0.09) * Matrix.CreateTranslation(x, y)))
        {
            context.DrawGeometry(null, Line(ghost, pulse * 1.3, 1.6 / radius), RunesShape.Value);
        }

        foreach (var p in _particles.AsSpan(0, 16))
        {
            var mist = Fraction(p.X + (_time * 0.006 * (0.4 + p.Speed)));
            Glow(context, (mist * (width + 300)) - 150, height - (p.Y * 60), 60 + (p.Size * 90), ghost, 0.10 * Math.Sin(mist * Math.PI));
        }

        foreach (var p in _particles.AsSpan(20, 30))
        {
            var life = Fraction((_time * (0.03 + (p.Speed * 0.03))) + p.Phase);
            var sway = Math.Sin((_time * 0.6) + (p.Phase * 30)) * 18;
            Dot(context, (p.X * width) + sway, height * (1 - (life * 0.55)), 1 + p.Size, "#8CF5B0", 0.55 * Math.Sin(life * Math.PI));
        }

        DrawCauldron(context, height);
    }

    // Звёзды мерцают, время от времени пролетает падающая звезда.
    private void DrawStars(DrawingContext context, double width, double height)
    {
        foreach (var p in _particles.AsSpan(0, 40))
        {
            var shine = 0.5 + (0.5 * Math.Sin((_time * (0.5 + p.Speed)) + (p.Phase * 40)));
            var (x, y) = (p.X * width, p.Y * height);
            Dot(context, x, y, 0.8 + p.Size, "#FFFFFF", 0.15 + (shine * 0.65));

            if (p.Size > 0.75)
            {
                Sparkle(context, x, y, 7 * shine, "#D9CCFF", shine * 0.6);
            }
        }

        const double period = 9;
        const double flight = 1.3;
        var moment = _time % period;

        if (moment < flight)
        {
            // Каждый раз звезда падает из другого места.
            var p = _particles[(int)(_time / period) % _particles.Length];
            var progress = moment / flight;
            var head = new Point((width * (0.25 + (p.X * 0.7))) - (progress * 340), (height * p.Y * 0.4) + (progress * 170));
            var fade = Math.Sin(progress * Math.PI);
            context.DrawLine(Line("#C9BEFF", fade * 0.3, 3), head, head + new Vector(80, -40));
            context.DrawLine(Line("#FFFFFF", fade * 0.8, 1.6), head, head + new Vector(38, -19));
        }

        DrawOrrery(context, width, height);
    }

    // Неровное дрожание огня: сумма несовпадающих по частоте волн около единицы.
    private double Flicker(double seed, double depth) =>
        1 + (depth * ((Math.Sin((_time * 5.3) + seed) * 0.4) + (Math.Sin((_time * 8.9) + (seed * 2.3)) * 0.25) + (Math.Sin((_time * 1.9) + (seed * 3.1)) * 0.35)));

    private static double Fraction(double value) => value - Math.Floor(value);

    private static void Dot(DrawingContext context, double x, double y, double radius, string color, double opacity) =>
        context.DrawEllipse(Solid(color, opacity), null, new Point(x, y), radius, radius);

    private static void Ring(DrawingContext context, double x, double y, double radius, string color, double opacity, double thickness) =>
        context.DrawEllipse(null, Line(color, opacity, thickness), new Point(x, y), radius, radius);

    private static void Glow(DrawingContext context, double x, double y, double radius, string color, double opacity) =>
        context.DrawEllipse(GlowBrush(color, opacity), null, new Point(x, y), radius, radius);

    private static void Sparkle(DrawingContext context, double x, double y, double radius, string color, double opacity)
    {
        if (opacity < 0.02)
        {
            return;
        }

        var pen = Line(color, opacity, 1.2);
        context.DrawLine(pen, new Point(x - radius, y), new Point(x + radius, y));
        context.DrawLine(pen, new Point(x, y - radius), new Point(x, y + radius));
    }

    private static Particle[] CreateParticles(int count)
    {
        // Постоянное зерно: расположение частиц одинаково при каждом запуске.
        var random = new Random(20240131);

        return [.. Enumerable.Range(0, count).Select(_ => new Particle(
            random.NextDouble(), random.NextDouble(), random.NextDouble(), random.NextDouble(), random.NextDouble()))];
    }

    // Единичные фигуры масштабируются при рисовании и не пересоздаются каждый кадр.
    // Создаются при первом показе: до запуска Avalonia фигуру построить нельзя.
    private static readonly Lazy<Geometry> SnowflakeShape = new(() => Lines(Enumerable.Range(0, 6).SelectMany(i => new Point[][]
    {
        [new(0, 0), Polar(0, 0, 1, i * 60)],
        [Polar(0, 0, 1, (i * 60) - 18), Polar(0, 0, 0.6, i * 60), Polar(0, 0, 1, (i * 60) + 18)],
    })));

    private static readonly Lazy<Geometry> StarShape =
        new(() => Lines([[.. Enumerable.Range(0, 6).Select(i => Polar(0, 0, 0.86, i * 144))]]));

    private static readonly Lazy<Geometry> RunesShape = new(() => Lines(Enumerable.Range(0, 20).Select(i =>
    {
        var foot = Polar(0, 0, 0.89, i * 18);
        var head = Polar(0, 0, 0.97, i * 18);
        return new[] { foot, head, Polar(0, 0, i % 2 == 0 ? 0.93 : 0.90, (i * 18) + 4), i % 3 == 0 ? foot : head };
    })));

    private readonly record struct Particle(double X, double Y, double Speed, double Phase, double Size);
}
