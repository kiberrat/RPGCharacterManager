using Avalonia.Controls.Primitives;
using Avalonia.Data;
using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.UI.Controls;
using RPGCharacterManager.UI.ViewModels.Dice;

namespace RPGCharacterManager.Tests.Dice;

/// <summary>
/// Помеха и преимущество выбираются на один бросок: забытый режим незаметно
/// занижал или завышал все следующие броски игрока.
/// </summary>
public sealed class DicePanelModeTests
{
    [Fact]
    public async Task Disadvantage_AppliesToOneRollOnly()
    {
        await using var context = await DiceTestContext.CreateAsync(100, 15, 3);
        using var panel = CreatePanel(context);
        panel.Expression = "1d20";
        panel.SetDisadvantageCommand.Execute(null);

        await panel.RollCommand.ExecuteAsync(null);
        Assert.Equal(RollMode.Disadvantage, panel.LastRoll!.Outcome.Mode);
        Assert.Equal(3, panel.LastRoll.Outcome.Total);
        Assert.True(panel.IsNormalMode);

        await panel.RollCommand.ExecuteAsync(null);
        Assert.Equal(RollMode.Normal, panel.LastRoll.Outcome.Mode);
        Assert.Single(panel.LastRoll.Outcome.Attempts);
    }

    [Fact]
    public async Task Advantage_AppliesToOneRollOnly()
    {
        await using var context = await DiceTestContext.CreateAsync(100, 15, 3);
        using var panel = CreatePanel(context);
        panel.Expression = "1d20";
        panel.SetAdvantageCommand.Execute(null);

        await panel.RollCommand.ExecuteAsync(null);

        Assert.Equal(15, panel.LastRoll!.Outcome.Total);
        Assert.True(panel.IsNormalMode);
    }

    [Fact]
    public async Task FailedRoll_KeepsChosenMode()
    {
        await using var context = await DiceTestContext.CreateAsync(100, 10);
        using var panel = CreatePanel(context);
        panel.Expression = "1d20 +";
        panel.SetDisadvantageCommand.Execute(null);

        await panel.RollCommand.ExecuteAsync(null);

        Assert.True(panel.HasError);
        Assert.True(panel.IsDisadvantageMode);
    }

    [Fact]
    public async Task RepeatingOldDisadvantage_KeepsItsModeButDoesNotChangePanel()
    {
        await using var context = await DiceTestContext.CreateAsync(100, 15, 3);
        using var panel = CreatePanel(context);
        var old = await context.Service.RollAsync(new RollRequest("1d20", RollMode.Disadvantage));

        await panel.RepeatCommand.ExecuteAsync(new RollRowViewModel(old.Value));

        Assert.Equal(RollMode.Disadvantage, panel.LastRoll!.Outcome.Mode);
        Assert.True(panel.IsNormalMode);
    }

    [Fact]
    public async Task ClickingModeButtons_ShownStateAlwaysMatchesRealMode()
    {
        await using var context = await DiceTestContext.CreateAsync(100, 10);
        using var panel = CreatePanel(context);
        CheckButtons(panel);
    }

    // Кнопки Avalonia привязаны к своему потоку, поэтому проверка целиком синхронна.
    private static void CheckButtons(DicePanelViewModel panel)
    {
        var normal = Button(panel, nameof(panel.IsNormalMode), panel.SetNormalCommand);
        var disadvantage = Button(panel, nameof(panel.IsDisadvantageMode), panel.SetDisadvantageCommand);

        void Check(RollMode expected)
        {
            Assert.Equal(expected, panel.Mode);
            Assert.Equal(expected == RollMode.Normal, normal.IsChecked);
            Assert.Equal(expected == RollMode.Disadvantage, disadvantage.IsChecked);
        }

        Check(RollMode.Normal);
        normal.Press();
        Check(RollMode.Normal);
        disadvantage.Press();
        Check(RollMode.Disadvantage);

        // Повторное нажатие гасит кнопку, значит, должно выключать и сам режим.
        disadvantage.Press();
        Check(RollMode.Normal);
    }

    private static PressableToggle Button(
        DicePanelViewModel panel,
        string property,
        System.Windows.Input.ICommand command)
    {
        var button = new PressableToggle { DataContext = panel, Command = command };
        button.Bind(ToggleButton.IsCheckedProperty, new Binding(property, BindingMode.OneWay));

        return button;
    }

    private static DicePanelViewModel CreatePanel(DiceTestContext context) => new(
        context.Service,
        context.Characters.Sheets,
        context.Characters.Formulas,
        new FixedSettingsService(new AppSettings { DiceAnimationEnabled = false }),
        new SilentEventBus(),
        new ImmediateDispatcher());

    private sealed class PressableToggle : BoundToggleButton
    {
        public void Press() => OnClick();
    }

    private sealed class SilentEventBus : IEventBus, IDisposable
    {
        public Task PublishAsync<TEvent>(TEvent payload, CancellationToken cancellationToken = default)
            where TEvent : notnull => Task.CompletedTask;

        public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, Task> handler)
            where TEvent : notnull => this;

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
            where TEvent : notnull => this;

        public void Dispose()
        {
        }
    }

    private sealed class ImmediateDispatcher : IUiDispatcher
    {
        public bool IsOnUiThread => true;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action)
        {
            action();

            return Task.CompletedTask;
        }
    }
}
