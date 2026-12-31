using Avalonia.Media;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.UI.Themes;

namespace RPGCharacterManager.UI.ViewModels.Documents;

/// <summary>
/// Карточка выбора оформления: название и цвета для маленького образца.
/// </summary>
public sealed class ThemeOption
{
    private ThemeOption(
        string title, ThemeMode? mode, AppDesign design, IBrush window, Color surface, Color border, Color text, Color accent)
    {
        Title = title;
        Mode = mode;
        Design = design;
        Window = window;
        Surface = new SolidColorBrush(surface);
        Border = new SolidColorBrush(border);
        Text = new SolidColorBrush(text);
        Accent = new SolidColorBrush(accent);
    }

    /// <summary>Название.</summary>
    public string Title { get; }

    /// <summary>Режим стандартного оформления; у дизайнов его нет.</summary>
    public ThemeMode? Mode { get; }

    /// <summary>Дизайн.</summary>
    public AppDesign Design { get; }

    /// <summary>Фон образца.</summary>
    public IBrush Window { get; }

    /// <summary>Карточка образца.</summary>
    public IBrush Surface { get; }

    /// <summary>Рамка образца.</summary>
    public IBrush Border { get; }

    /// <summary>Текст образца.</summary>
    public IBrush Text { get; }

    /// <summary>Акцент образца.</summary>
    public IBrush Accent { get; }

    /// <summary>Все варианты: сначала стандартные, затем дизайны.</summary>
    public static IReadOnlyList<ThemeOption> All { get; } = CreateAll();

    /// <summary>Находит вариант, соответствующий настройкам.</summary>
    /// <param name="settings">Настройки.</param>
    /// <returns>Выбранный вариант.</returns>
    public static ThemeOption Find(AppSettings settings) =>
        All.FirstOrDefault(option => settings.Design == AppDesign.Standard
            ? option.Mode == settings.Theme
            : option.Design == settings.Design) ?? All[0];

    /// <summary>Записывает вариант в настройки.</summary>
    /// <param name="settings">Изменяемые настройки.</param>
    public void WriteTo(AppSettings settings)
    {
        settings.Design = Design;

        // Режим сохраняется и под дизайном: к нему возвращаются без повторной настройки.
        if (Mode is { } mode)
        {
            settings.Theme = mode;
        }
    }

    private static List<ThemeOption> CreateAll()
    {
        var dark = Color.Parse("#1C1C1E");
        var light = Color.Parse("#F6F6F8");
        var accent = Color.Parse("#0A84FF");

        List<ThemeOption> options =
        [
            new("Тёмная", ThemeMode.Dark, AppDesign.Standard, new SolidColorBrush(dark),
                Color.Parse("#2C2C2E"), Color.Parse("#3A3A3D"), Color.Parse("#F2F2F7"), accent),
            new("Светлая", ThemeMode.Light, AppDesign.Standard, new SolidColorBrush(light),
                Colors.White, Color.Parse("#DDDDE3"), Color.Parse("#1C1C1E"), accent),
            new("Как в Windows", ThemeMode.System, AppDesign.Standard,
                new LinearGradientBrush
                {
                    GradientStops = { new(dark, 0), new(dark, 0.5), new(light, 0.5), new(light, 1) },
                },
                Color.Parse("#2C2C2E"), Color.Parse("#3A3A3D"), Color.Parse("#F2F2F7"), accent),
        ];

        options.AddRange(DesignPalettes.All.Select(palette => new ThemeOption(
            palette.Title, null, palette.Design, new SolidColorBrush(palette.Window),
            palette.Surface, palette.Border, palette.Text, palette.Accent)));

        return options;
    }
}
