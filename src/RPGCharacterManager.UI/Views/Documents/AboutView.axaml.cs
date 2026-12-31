using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RPGCharacterManager.UI.Views.Documents;

/// <summary>
/// Представление сведений о приложении.
/// </summary>
public partial class AboutView : UserControl
{
    /// <summary>
    /// Создаёт представление документа обзора.
    /// </summary>
    public AboutView() => AvaloniaXamlLoader.Load(this);
}
