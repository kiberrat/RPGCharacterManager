using RPGCharacterManager.Core.Abstractions.Distribution;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Core.Events;
using RPGCharacterManager.Core.Models.Settings;

namespace RPGCharacterManager.Infrastructure.Diagnostics;

/// <summary>Применяет сохранённое согласие после загрузки настроек, избегая зависимости logger → settings → logger.</summary>
public sealed class DiagnosticsCoordinator : IDisposable
{
    private readonly IDisposable _subscription;

    /// <summary>Подключает согласие к диагностике.</summary>
    /// <param name="settings">Уже загруженные настройки.</param>
    /// <param name="events">Шина изменений.</param>
    /// <param name="diagnostics">Обезличенная диагностика.</param>
    public DiagnosticsCoordinator(ISettingsService settings, IEventBus events, IDiagnosticsService diagnostics)
    {
        void Apply(AppSettings value) => diagnostics.SetConsent(value.ShareDiagnostics ? value.DiagnosticId : null);
        Apply(settings.Current);
        _subscription = events.Subscribe<SettingsChangedEvent>(change => Apply(change.Settings));
    }

    /// <inheritdoc />
    public void Dispose() => _subscription.Dispose();
}
