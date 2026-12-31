using System.Collections.Frozen;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using RPGCharacterManager.Core.Abstractions.Presentation;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.Shared.Guards;
using RPGCharacterManager.UI.Themes;

namespace RPGCharacterManager.UI.Services;

/// <summary>
/// Применение темы, акцентного цвета и размера шрифта к работающему приложению.
///
/// Все значения подставляются в ресурсы приложения, на которые разметка ссылается
/// через <c>DynamicResource</c>, поэтому оформление меняется без перезапуска.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private const string AccentColorResourceKey = "AppAccentColor";
    private const string AccentHoverColorResourceKey = "AppAccentHoverColor";
    private const string AccentPressedColorResourceKey = "AppAccentPressedColor";
    private const string FontSizeResourceKey = "AppFontSize";
    private const string SmallFontSizeResourceKey = "AppFontSizeSmall";
    private const string LargeFontSizeResourceKey = "AppFontSizeLarge";
    private const string TitleFontSizeResourceKey = "AppFontSizeTitle";

    private const double SmallFontSizeOffset = -2.0;
    private const double LargeFontSizeOffset = 4.0;
    private const double TitleFontSizeOffset = 8.0;

    /// <summary>
    /// Палитра акцентных цветов: основной оттенок, оттенок наведения и оттенок нажатия.
    /// </summary>
    private static readonly FrozenDictionary<AccentColor, (string Base, string Hover, string Pressed)> AccentPalette =
        new Dictionary<AccentColor, (string Base, string Hover, string Pressed)>
        {
            [AccentColor.Blue] = ("#FF0A84FF", "#FF3D9BFF", "#FF0060DF"),
            [AccentColor.Red] = ("#FFFF453A", "#FFFF6A61", "#FFD93026"),
            [AccentColor.Green] = ("#FF30D158", "#FF57DC79", "#FF23A845"),
            [AccentColor.Purple] = ("#FFBF5AF2", "#FFCC7CF5", "#FF9A3FC7"),
            [AccentColor.Orange] = ("#FFFF9F0A", "#FFFFB340", "#FFDB8500"),
        }.ToFrozenDictionary();

    /// <summary>Цвета темы Fluent и то, чем их заменяет дизайн.</summary>
    private static readonly (string Key, Func<DesignPalette, Color> Select)[] StandardControlColors =
    [
        ("SystemAccentColor", palette => palette.Accent),
        ("SystemAccentColorDark1", palette => palette.AccentPressed),
        ("SystemAccentColorDark2", palette => palette.AccentPressed),
        ("SystemAccentColorDark3", palette => palette.AccentPressed),
        ("SystemAccentColorLight1", palette => palette.AccentHover),
        ("SystemAccentColorLight2", palette => palette.AccentHover),
        ("SystemAccentColorLight3", palette => palette.AccentHover),
        ("SystemRegionColor", palette => palette.Window),
        ("SystemAltHighColor", palette => palette.Raised),
        ("SystemAltMediumHighColor", palette => palette.Raised),
        ("SystemAltMediumColor", palette => palette.Raised),
        ("SystemAltMediumLowColor", palette => palette.Raised),
        ("SystemAltLowColor", palette => palette.Raised),
        ("SystemBaseHighColor", palette => palette.Text),
        ("SystemBaseMediumHighColor", palette => palette.Text),
        ("SystemBaseMediumColor", palette => palette.TextSecondary),
        ("SystemBaseMediumLowColor", palette => palette.TextDisabled),
        ("SystemBaseLowColor", palette => palette.Border),
        ("SystemChromeMediumColor", palette => palette.Surface),
        ("SystemChromeMediumLowColor", palette => palette.Raised),
        ("SystemChromeLowColor", palette => palette.Sidebar),
        ("SystemChromeHighColor", palette => palette.TextDisabled),
        ("SystemChromeAltLowColor", palette => palette.Text),
        ("SystemChromeDisabledHighColor", palette => palette.Border),
        ("SystemChromeDisabledLowColor", palette => palette.TextDisabled),
        ("SystemListLowColor", palette => palette.Hover),
        ("SystemListMediumColor", palette => palette.Border),
    ];

    /// <inheritdoc />
    public ThemeMode CurrentTheme { get; private set; } = ThemeMode.Dark;

    /// <inheritdoc />
    public AccentColor CurrentAccent { get; private set; } = AccentColor.Blue;

    /// <inheritdoc />
    public void Apply(AppSettings settings)
    {
        Guard.NotNull(settings);

        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        var design = DesignPalettes.Find(settings.Design);

        // Цвета подставляются раньше варианта: иначе интерфейс успел бы
        // перерисоваться дизайном со старым акцентом.
        if (design is null)
        {
            ApplyAccent(application, settings.Accent);
        }
        else
        {
            application.Resources.ThemeDictionaries.TryAdd(design.Variant, design.CreateResources());
            SetAccent(application, design.Accent, design.AccentHover, design.AccentPressed);
        }

        ApplyStandardControlColors(application, design);
        application.RequestedThemeVariant = design?.Variant ?? ToThemeVariant(settings.Theme);
        ApplyFontSize(application, settings.FontSize);

        CurrentTheme = settings.Theme;
        CurrentAccent = settings.Accent;
    }

    private static ThemeVariant ToThemeVariant(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => ThemeVariant.Light,
        ThemeMode.Dark => ThemeVariant.Dark,
        // ThemeVariant.Default означает «следовать настройке операционной системы».
        _ => ThemeVariant.Default,
    };

    private static void ApplyAccent(Application application, AccentColor accent)
    {
        if (!AccentPalette.TryGetValue(accent, out var palette))
        {
            palette = AccentPalette[AccentColor.Blue];
        }

        SetAccent(application, Color.Parse(palette.Base), Color.Parse(palette.Hover), Color.Parse(palette.Pressed));
    }

    private static void SetAccent(Application application, Color accent, Color hover, Color pressed)
    {
        application.Resources[AccentColorResourceKey] = accent;
        application.Resources[AccentHoverColorResourceKey] = hover;
        application.Resources[AccentPressedColorResourceKey] = pressed;
    }

    /// <summary>
    /// Передаёт цвета дизайна стандартным элементам: спискам выбора, полям ввода,
    /// переключателям и подсказкам. Без этого они остались бы чёрно-серыми.
    /// Стандартному оформлению возвращаются исходные цвета темы Fluent.
    /// </summary>
    private static void ApplyStandardControlColors(Application application, DesignPalette? design)
    {
        foreach (var (key, select) in StandardControlColors)
        {
            if (design is null)
            {
                application.Resources.Remove(key);
            }
            else
            {
                application.Resources[key] = select(design);
            }
        }
    }

    private static void ApplyFontSize(Application application, double baseFontSize)
    {
        application.Resources[FontSizeResourceKey] = baseFontSize;
        application.Resources[SmallFontSizeResourceKey] = baseFontSize + SmallFontSizeOffset;
        application.Resources[LargeFontSizeResourceKey] = baseFontSize + LargeFontSizeOffset;
        application.Resources[TitleFontSizeResourceKey] = baseFontSize + TitleFontSizeOffset;
    }
}
