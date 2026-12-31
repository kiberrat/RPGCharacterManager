using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using RPGCharacterManager.Core.Models.Settings;

namespace RPGCharacterManager.UI.Themes;

/// <summary>
/// Палитра одного дизайна: все цвета интерфейса, шрифт заголовков и скругления.
///
/// Названия цветов совпадают с ресурсами <c>Palette.axaml</c>, поэтому дизайн
/// подменяет их целиком и не требует правок в разметке представлений.
/// </summary>
public sealed class DesignPalette
{
    /// <summary>Дизайн, которому принадлежит палитра.</summary>
    public required AppDesign Design { get; init; }

    /// <summary>Название для пользователя.</summary>
    public required string Title { get; init; }

    /// <summary>Светлый дизайн: стандартные элементы берутся из светлой темы.</summary>
    public bool IsLight { get; init; }

    /// <summary>Фон окна.</summary>
    public required Color Window { get; init; }

    /// <summary>Фон боковой панели.</summary>
    public required Color Sidebar { get; init; }

    /// <summary>Поверхность карточек.</summary>
    public required Color Surface { get; init; }

    /// <summary>Приподнятая поверхность: кнопки.</summary>
    public required Color Raised { get; init; }

    /// <summary>Поверхность под указателем.</summary>
    public required Color Hover { get; init; }

    /// <summary>Рамки.</summary>
    public required Color Border { get; init; }

    /// <summary>Разделители.</summary>
    public required Color Separator { get; init; }

    /// <summary>Основной текст.</summary>
    public required Color Text { get; init; }

    /// <summary>Вторичный текст.</summary>
    public required Color TextSecondary { get; init; }

    /// <summary>Недоступный текст.</summary>
    public required Color TextDisabled { get; init; }

    /// <summary>Заголовки.</summary>
    public required Color Heading { get; init; }

    /// <summary>Акцент: главное действие и выбранное.</summary>
    public required Color Accent { get; init; }

    /// <summary>Акцент под указателем.</summary>
    public required Color AccentHover { get; init; }

    /// <summary>Нажатый акцент.</summary>
    public required Color AccentPressed { get; init; }

    /// <summary>Текст поверх акцента.</summary>
    public required Color OnAccent { get; init; }

    /// <summary>Успех.</summary>
    public required Color Success { get; init; }

    /// <summary>Предупреждение.</summary>
    public required Color Warning { get; init; }

    /// <summary>Ошибка.</summary>
    public required Color Danger { get; init; }

    /// <summary>Шрифт заголовков с запасными вариантами.</summary>
    public required string DisplayFont { get; init; }

    /// <summary>Скругление кнопок; у карточек оно больше, у мелочей меньше.</summary>
    public required double Radius { get; init; }

    /// <summary>
    /// Вариант темы Avalonia. Всё, чего нет в палитре, наследуется от тёмной
    /// или светлой темы.
    /// </summary>
    public ThemeVariant Variant => _variant ??=
        new ThemeVariant(Design.ToString(), IsLight ? ThemeVariant.Light : ThemeVariant.Dark);

    private ThemeVariant? _variant;

    /// <summary>Собирает словарь ресурсов дизайна.</summary>
    /// <returns>Ресурсы под теми же ключами, что и в общей палитре.</returns>
    public ResourceDictionary CreateResources()
    {
        var resources = new ResourceDictionary();

        foreach (var (name, color) in new (string Name, Color Color)[]
                 {
                     ("Window", Window), ("Sidebar", Sidebar), ("Surface", Surface),
                     ("SurfaceRaised", Raised), ("SurfaceHover", Hover), ("Border", Border),
                     ("Separator", Separator), ("TextPrimary", Text), ("TextSecondary", TextSecondary),
                     ("TextDisabled", TextDisabled), ("Heading", Heading), ("OnAccent", OnAccent),
                     ("Success", Success), ("Warning", Warning), ("Danger", Danger),
                 })
        {
            resources[$"App{name}Color"] = color;
            resources[$"App{name}Brush"] = new ImmutableSolidColorBrush(color);
        }

        resources["AppSelectionBrush"] = new ImmutableSolidColorBrush(Text, IsLight ? 0.08 : 0.10);
        resources["AppFontFamilyDisplay"] = new FontFamily(DisplayFont);
        resources["AppCornerRadius"] = new CornerRadius(Radius);
        resources["AppCornerRadiusLarge"] = new CornerRadius(Radius * 1.5);
        resources["AppCornerRadiusSmall"] = new CornerRadius(Radius * 0.75);

        return resources;
    }
}
