using Avalonia.Controls.Primitives;

namespace RPGCharacterManager.UI.Controls;

/// <summary>
/// Переключатель, вид которого определяет только модель представления.
///
/// Обычный <see cref="ToggleButton"/> при нажатии сам меняет <c>IsChecked</c>,
/// ещё до выполнения команды. При односторонней привязке он расходится с моделью,
/// если значение в ней осталось прежним: кнопка «Помеха» гасла, а помеха действовала.
/// </summary>
public class BoundToggleButton : ToggleButton
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    /// <inheritdoc />
    protected override void Toggle()
    {
        // Состояние меняет команда, а кнопка получает его через привязку.
    }
}
