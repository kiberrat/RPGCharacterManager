using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RPGCharacterManager.UI.Views.Documents;

/// <summary>
/// Представление новой вкладки с плитками разделов.
/// </summary>
public partial class NewTabView : UserControl
{
    /// <summary>
    /// Создаёт представление новой вкладки.
    /// </summary>
    public NewTabView() => AvaloniaXamlLoader.Load(this);
}
