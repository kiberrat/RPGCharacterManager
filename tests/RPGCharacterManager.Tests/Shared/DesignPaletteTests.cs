using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.UI.Controls;
using RPGCharacterManager.UI.Themes;
using RPGCharacterManager.UI.ViewModels.Documents;

namespace RPGCharacterManager.Tests.Shared;

/// <summary>
/// Проверка дизайнов: у каждого есть палитра, и любой текст в ней читается.
/// </summary>
public sealed class DesignPaletteTests
{
    /// <summary>Наименьший контраст обычного текста по рекомендациям WCAG AA.</summary>
    private const double ReadableContrast = 4.5;

    public static TheoryData<AppDesign> Designs =>
        [.. Enum.GetValues<AppDesign>().Where(design => design != AppDesign.Standard)];

    [Fact]
    public void ДизайновВосемь_ИКаждыйМожноВыбрать()
    {
        Assert.Equal(8, DesignPalettes.All.Count);
        Assert.Equal(8, DesignPalettes.All.Select(palette => palette.Variant).Distinct().Count());
        Assert.All(
            Enum.GetValues<AppDesign>(),
            design => Assert.Contains(ThemeOption.All, option => option.Design == design));
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void ТекстЧитаетсяНаЛюбойПоверхности(AppDesign design)
    {
        var palette = DesignPalettes.Find(design)!;
        var surfaces = new[] { palette.Window, palette.Sidebar, palette.Surface, palette.Raised };

        foreach (var surface in surfaces)
        {
            AssertReadable(palette.Text, surface, "текст");
            AssertReadable(palette.TextSecondary, surface, "вторичный текст");
            AssertReadable(palette.Heading, surface, "заголовок");
            AssertReadable(palette.Danger, surface, "ошибка");
            AssertReadable(palette.Warning, surface, "предупреждение");
            AssertReadable(palette.Success, surface, "успех");
        }

        AssertReadable(palette.Text, palette.Hover, "текст под указателем");

        foreach (var accent in new[] { palette.Accent, palette.AccentHover, palette.AccentPressed })
        {
            AssertReadable(palette.OnAccent, accent, "текст главной кнопки");
        }
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void ДизайнНаследуетНужнуюТему_ИЗадаётВсеРесурсы(AppDesign design)
    {
        var palette = DesignPalettes.Find(design)!;
        var resources = palette.CreateResources();

        Assert.Equal(palette.IsLight ? ThemeVariant.Light : ThemeVariant.Dark, palette.Variant.InheritVariant);
        Assert.Contains("AppHeadingBrush", resources.Keys);
        Assert.Contains("AppOnAccentBrush", resources.Keys);
        Assert.Contains("AppSelectionBrush", resources.Keys);
    }

    [Fact]
    public void ВыборДизайна_СохраняетПрежнийРежим_ИВозвращаетсяКНему()
    {
        var settings = new AppSettings { Theme = ThemeMode.Light };

        ThemeOption.All.Single(option => option.Design == AppDesign.Lava).WriteTo(settings);

        Assert.Equal(AppDesign.Lava, settings.Design);
        Assert.Equal(ThemeMode.Light, settings.Theme);
        Assert.Equal(AppDesign.Lava, settings.Clone().Design);
        Assert.False(new AppSettings { DesignAnimationEnabled = false }.Clone().DesignAnimationEnabled);
        Assert.Equal(AppDesign.Lava, ThemeOption.Find(settings).Design);

        ThemeOption.All.Single(option => option.Mode == ThemeMode.Dark).WriteTo(settings);

        Assert.Equal(AppDesign.Standard, settings.Design);
        Assert.Equal(ThemeMode.Dark, ThemeOption.Find(settings).Mode);
    }

    [Theory]
    [InlineData(AppDesign.Lava, true, true, WindowState.Normal, true)]
    [InlineData(AppDesign.Lava, true, true, WindowState.Maximized, true)]
    [InlineData(AppDesign.Lava, false, true, WindowState.Normal, false)]
    [InlineData(AppDesign.Lava, true, false, WindowState.Normal, false)]
    [InlineData(AppDesign.Lava, true, true, WindowState.Minimized, false)]
    [InlineData(AppDesign.Standard, true, true, WindowState.Normal, false)]
    public void ФонДвижетсяТолькоВАктивномОкнеДизайна(
        AppDesign design, bool isAnimated, bool isActive, WindowState state, bool expected) =>
        Assert.Equal(expected, DesignMotion.ShouldRun(design, isAnimated, isActive, state));

    private static void AssertReadable(Color text, Color surface, string what)
    {
        var (first, second) = (Luminance(text), Luminance(surface));
        var contrast = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);

        Assert.True(contrast >= ReadableContrast, $"{what}: {text} на {surface} — {contrast:0.00}");
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }
}
