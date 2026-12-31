using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RPGCharacterManager.Core.Abstractions.Data;
using RPGCharacterManager.Core.Abstractions.Distribution;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Core.Abstractions.Presentation;
using RPGCharacterManager.Core.Events;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.Shared.Guards;
using RPGCharacterManager.UI.Logging;
using RPGCharacterManager.UI.Shell;

namespace RPGCharacterManager.UI.ViewModels.Documents;

/// <summary>
/// Панель «Настройки»: редактирование пользовательских параметров приложения.
///
/// Изменение любого параметра сразу сохраняется и применяется — отдельная кнопка
/// сохранения не требуется, что соответствует требованию автоматического сохранения
/// из документа STYLE_GUIDE.
/// </summary>
public sealed partial class SettingsViewModel : DocumentViewModelBase, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly INotificationService _notifications;
    private readonly IAppPathService _paths;
    private readonly IApplicationUpdateService _updates;
    private readonly IDiagnosticsService _diagnostics;
    private readonly IBackupService _backups;
    private readonly IDialogService _dialogs;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly IDisposable _settingsSubscription;

    /// <summary>
    /// Признак выполнения программного обновления свойств.
    /// Не даёт загрузке значений из настроек повторно запустить их сохранение.
    /// </summary>
    private bool _isApplyingExternalUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStandardDesign))]
    private ThemeOption _selectedTheme = ThemeOption.All[0];

    [ObservableProperty]
    private bool _designAnimationEnabled;

    [ObservableProperty]
    private AccentColor _accent;

    [ObservableProperty]
    private double _fontSize;

    [ObservableProperty]
    private double _interfaceScale;

    [ObservableProperty]
    private int _backupIntervalHours;

    [ObservableProperty]
    private int _backupRetentionDays;

    [ObservableProperty]
    private int _diceHistoryLimit;

    [ObservableProperty]
    private bool _diceAnimationEnabled;

    [ObservableProperty]
    private bool _shareDiagnostics;

    [ObservableProperty]
    private string _diagnosticsStatus = "Сбор выключен, пока вы не поставите галочку.";

    [ObservableProperty]
    private bool _isSendingDiagnostics;

    [ObservableProperty]
    private string _updateStatusText = string.Empty;

    [ObservableProperty]
    private string _updateReleaseNotes = string.Empty;

    [ObservableProperty]
    private int _updateProgress;

    [ObservableProperty]
    private bool _isUpdateAvailable;

    [ObservableProperty]
    private bool _isUpdateDownloaded;

    [ObservableProperty]
    private bool _isUpdating;

    /// <summary>
    /// Создаёт модель представления документа настроек.
    /// </summary>
    /// <param name="settings">Служба пользовательских настроек.</param>
    /// <param name="notifications">Служба всплывающих уведомлений.</param>
    /// <param name="paths">Служба путей пользовательских данных.</param>
    /// <param name="updates">Служба обновления приложения.</param>
    /// <param name="diagnostics">Добровольная диагностика.</param>
    /// <param name="backups">Служба резервного копирования.</param>
    /// <param name="dialogs">Служба диалогов.</param>
    /// <param name="eventBus">Шина событий.</param>
    /// <param name="dispatcher">Диспетчер потока пользовательского интерфейса.</param>
    /// <param name="about">Сведения о приложении и хранилище данных.</param>
    /// <param name="logger">Журналировщик.</param>
    public SettingsViewModel(
        ISettingsService settings,
        INotificationService notifications,
        IAppPathService paths,
        IApplicationUpdateService updates,
        IDiagnosticsService diagnostics,
        IBackupService backups,
        IDialogService dialogs,
        IEventBus eventBus,
        IUiDispatcher dispatcher,
        AboutViewModel about,
        ILogger<SettingsViewModel> logger)
        : base(CoreShellContributor.SettingsDocumentId, "Настройки")
    {
        _settings = Guard.NotNull(settings);
        _notifications = Guard.NotNull(notifications);
        _paths = Guard.NotNull(paths);
        _updates = Guard.NotNull(updates);
        _diagnostics = Guard.NotNull(diagnostics);
        _backups = Guard.NotNull(backups);
        _dialogs = Guard.NotNull(dialogs);
        About = Guard.NotNull(about);
        _logger = Guard.NotNull(logger);

        Guard.NotNull(eventBus);
        Guard.NotNull(dispatcher);

        // Настройки могут измениться и вне этого документа — например,
        // сочетанием клавиш изменения масштаба. Страница обязана оставаться
        // согласованной с фактическими значениями.
        _settingsSubscription = eventBus.SubscribeOnUiThread<SettingsChangedEvent>(
            dispatcher,
            _ => LoadFromSettings());

        LoadFromSettings();
        UpdateStatusText = GetInitialUpdateStatus();
    }

    /// <summary>Сведения о приложении и хранилище данных.</summary>
    public AboutViewModel About { get; }

    /// <inheritdoc />
    public void Dispose() => _settingsSubscription.Dispose();

    /// <inheritdoc />
    public override Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        // Проверка хранилища идёт в стороне: открытие настроек её не ждёт.
        About.RefreshCommand.Execute(null);

        return Task.CompletedTask;
    }

    /// <summary>Доступные варианты оформления.</summary>
    public IReadOnlyList<ThemeOption> ThemeOptions => ThemeOption.All;

    /// <summary>Выбрано стандартное оформление: только в нём действует выбор акцента.</summary>
    public bool IsStandardDesign => SelectedTheme.Design == AppDesign.Standard;

    /// <summary>Доступные акцентные цвета.</summary>
    public IReadOnlyList<AccentOption> AccentOptions { get; } =
    [
        new(AccentColor.Blue, "Синий"),
        new(AccentColor.Red, "Красный"),
        new(AccentColor.Green, "Зелёный"),
        new(AccentColor.Purple, "Фиолетовый"),
        new(AccentColor.Orange, "Оранжевый"),
    ];

    /// <summary>Минимально допустимый размер шрифта.</summary>
    public double MinimumFontSize { get; } = AppSettings.MinimumFontSize;

    /// <summary>Максимально допустимый размер шрифта.</summary>
    public double MaximumFontSize { get; } = AppSettings.MaximumFontSize;

    /// <summary>Минимально допустимый масштаб интерфейса.</summary>
    public double MinimumInterfaceScale { get; } = AppSettings.MinimumInterfaceScale;

    /// <summary>Максимально допустимый масштаб интерфейса.</summary>
    public double MaximumInterfaceScale { get; } = AppSettings.MaximumInterfaceScale;

    /// <summary>Каталог пользовательских данных.</summary>
    public string DataDirectory => _paths.DataDirectory;

    /// <summary>Каталог журналов работы приложения.</summary>
    public string LogsDirectory => _paths.LogsDirectory;

    /// <summary>Версия приложения.</summary>
    public string Version => _updates.CurrentVersion;

    /// <summary>Можно ли сейчас проверить наличие обновления.</summary>
    public bool CanCheckUpdates => _updates.IsConfigured && _updates.IsInstalled && !IsUpdating;

    /// <summary>Можно ли загрузить найденное обновление.</summary>
    public bool CanDownloadUpdate => IsUpdateAvailable && !IsUpdateDownloaded && !IsUpdating;

    /// <summary>Можно ли установить загруженное обновление.</summary>
    public bool CanInstallUpdate => IsUpdateDownloaded && !IsUpdating;

    /// <summary>Проверяет наличие новой версии.</summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Задача проверки.</returns>
    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    private async Task CheckUpdatesAsync(CancellationToken cancellationToken)
    {
        IsUpdating = true;
        UpdateStatusText = "Проверяем обновления…";
        UpdateProgress = 0;
        RefreshUpdateCommands();
        try
        {
            var result = await _updates.CheckAsync(cancellationToken).ConfigureAwait(true);
            if (result.IsFailure)
            {
                UpdateStatusText = result.Error!;
                return;
            }

            var update = result.Value;
            IsUpdateAvailable = update is not null;
            IsUpdateDownloaded = false;
            UpdateReleaseNotes = update?.ReleaseNotes ?? string.Empty;
            UpdateStatusText = update is null
                ? $"Установлена последняя версия: {_updates.CurrentVersion}."
                : $"Доступна версия {update.Version}. Размер: {FormatSize(update.DownloadSizeBytes)}.";
        }
        finally
        {
            IsUpdating = false;
            RefreshUpdateCommands();
        }
    }

    /// <summary>Загружает найденную версию.</summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Задача загрузки.</returns>
    [RelayCommand(CanExecute = nameof(CanDownloadUpdate))]
    private async Task DownloadUpdateAsync(CancellationToken cancellationToken)
    {
        IsUpdating = true;
        UpdateStatusText = "Загружаем обновление…";
        RefreshUpdateCommands();
        try
        {
            var progress = new Progress<int>(value =>
            {
                UpdateProgress = value;
                UpdateStatusText = $"Загружаем обновление… {value}%";
            });
            var result = await _updates.DownloadAsync(progress, cancellationToken).ConfigureAwait(true);
            if (result.IsFailure)
            {
                UpdateStatusText = result.Error!;
                return;
            }

            IsUpdateDownloaded = true;
            UpdateStatusText = "Обновление загружено и готово к установке.";
        }
        finally
        {
            IsUpdating = false;
            RefreshUpdateCommands();
        }
    }

    /// <summary>Создаёт резервную копию и запускает установку с перезапуском.</summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Задача подготовки установки.</returns>
    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync(CancellationToken cancellationToken)
    {
        if (!await _dialogs.ShowConfirmationAsync(
                "Установить обновление",
                "Приложение создаст резервную копию, закроется, установит обновление и запустится снова.")
            .ConfigureAwait(true))
        {
            return;
        }

        IsUpdating = true;
        UpdateStatusText = "Создаём резервную копию перед обновлением…";
        RefreshUpdateCommands();
        try
        {
            var backup = await _backups.CreateBackupAsync(
                "Перед обновлением приложения",
                false,
                cancellationToken).ConfigureAwait(true);
            if (backup.IsFailure)
            {
                UpdateStatusText = $"Обновление отменено: {backup.Error}";
                await _dialogs.ShowErrorAsync("Обновление", UpdateStatusText).ConfigureAwait(true);
                return;
            }

            UpdateStatusText = "Перезапускаем приложение для установки…";
            var result = _updates.ApplyAndRestart();
            if (result.IsFailure)
            {
                UpdateStatusText = result.Error!;
                await _dialogs.ShowErrorAsync("Обновление", result.Error!).ConfigureAwait(true);
            }
        }
        finally
        {
            IsUpdating = false;
            RefreshUpdateCommands();
        }
    }

    private string GetInitialUpdateStatus()
    {
        if (!_updates.IsConfigured)
        {
            return "Локальная тестовая сборка: источник обновлений будет подключён при публикации.";
        }

        return _updates.IsInstalled
            ? $"Текущая версия: {_updates.CurrentVersion}."
            : "Автообновление станет доступно после установки через Setup.exe.";
    }

    private void RefreshUpdateCommands()
    {
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CanDownloadUpdate));
        OnPropertyChanged(nameof(CanInstallUpdate));
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        DownloadUpdateCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
    }

    private static string FormatSize(long bytes) => bytes <= 0
        ? "не указан"
        : $"{bytes / 1024d / 1024d:0.0} МБ";
    /// <summary>
    /// Открывает каталог пользовательских данных в проводнике.
    /// </summary>
    [RelayCommand]
    private void OpenDataFolder() => OpenFolder(_paths.DataDirectory);

    /// <summary>
    /// Открывает каталог журналов в проводнике.
    /// </summary>
    [RelayCommand]
    private void OpenLogsFolder() => OpenFolder(_paths.LogsDirectory);

    /// <summary>
    /// Открывает каталог в проводнике операционной системы.
    /// </summary>
    /// <param name="path">Полный путь к каталогу.</param>
    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            UiLog.FolderOpenFailed(_logger, exception, path);
            _notifications.Show("Не удалось открыть папку", NotificationKind.Warning);
        }
    }

    /// <summary>
    /// Возвращает все параметры к значениям по умолчанию.
    /// </summary>
    /// <returns>Задача, завершающаяся после сохранения параметров.</returns>
    [RelayCommand]
    private async Task RestoreDefaultsAsync()
    {
        var defaults = new AppSettings();

        await ApplyAsync(settings =>
        {
            settings.Theme = defaults.Theme;
            settings.Design = defaults.Design;
            settings.DesignAnimationEnabled = defaults.DesignAnimationEnabled;
            settings.Accent = defaults.Accent;
            settings.FontSize = defaults.FontSize;
            settings.InterfaceScale = defaults.InterfaceScale;
            settings.BackupIntervalHours = defaults.BackupIntervalHours;
            settings.BackupRetentionDays = defaults.BackupRetentionDays;
            settings.DiceHistoryLimit = defaults.DiceHistoryLimit;
            settings.DiceAnimationEnabled = defaults.DiceAnimationEnabled;
            settings.ShareDiagnostics = false;
            settings.DiagnosticId = null;
        }).ConfigureAwait(true);

        LoadFromSettings();
        _notifications.Show("Параметры возвращены к значениям по умолчанию", NotificationKind.Success);
    }

    partial void OnSelectedThemeChanged(ThemeOption value) => Persist(value.WriteTo);

    partial void OnDesignAnimationEnabledChanged(bool value) =>
        Persist(settings => settings.DesignAnimationEnabled = value);

    partial void OnAccentChanged(AccentColor value) => Persist(settings => settings.Accent = value);

    partial void OnFontSizeChanged(double value) => Persist(settings => settings.FontSize = value);

    partial void OnInterfaceScaleChanged(double value) => Persist(settings => settings.InterfaceScale = value);

    partial void OnBackupIntervalHoursChanged(int value) =>
        Persist(settings => settings.BackupIntervalHours = value);

    partial void OnBackupRetentionDaysChanged(int value) =>
        Persist(settings => settings.BackupRetentionDays = value);

    partial void OnDiceHistoryLimitChanged(int value) => Persist(settings => settings.DiceHistoryLimit = value);

    partial void OnIsUpdatingChanged(bool value) => RefreshUpdateCommands();

    partial void OnIsUpdateAvailableChanged(bool value) => RefreshUpdateCommands();

    partial void OnIsUpdateDownloadedChanged(bool value) => RefreshUpdateCommands();

    partial void OnDiceAnimationEnabledChanged(bool value) =>
        Persist(settings => settings.DiceAnimationEnabled = value);

    partial void OnShareDiagnosticsChanged(bool value)
    {
        Persist(settings =>
        {
            settings.ShareDiagnostics = value;
            settings.DiagnosticId = value ? settings.DiagnosticId ?? Guid.NewGuid().ToString("N") : null;
        });
        OnPropertyChanged(nameof(DiagnosticCode));
        SendDiagnosticsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Код для добровольного сопоставления жалобы со статистикой.</summary>
    public string DiagnosticCode => _settings.Current.ShareDiagnostics
        ? _settings.Current.DiagnosticId ?? string.Empty
        : "Не создан — обмен диагностикой выключен";

    /// <summary>Можно отправить очередь по запросу пользователя.</summary>
    public bool CanSendDiagnostics => ShareDiagnostics && _diagnostics.IsConfigured && !IsSendingDiagnostics;

    partial void OnIsSendingDiagnosticsChanged(bool value) => SendDiagnosticsCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanSendDiagnostics))]
    private async Task SendDiagnosticsAsync(CancellationToken cancellationToken)
    {
        IsSendingDiagnostics = true;
        try
        {
            var result = await _diagnostics.SendNowAsync(cancellationToken).ConfigureAwait(true);
            DiagnosticsStatus = result.IsSuccess
                ? $"Отправка проверена. Пакетов осталось в очереди: {_diagnostics.PendingBatches}."
                : result.Error ?? "Не удалось отправить диагностику.";
        }
        finally { IsSendingDiagnostics = false; }
    }

    private void LoadFromSettings()
    {
        _isApplyingExternalUpdate = true;

        try
        {
            var current = _settings.Current;

            SelectedTheme = ThemeOption.Find(current);
            DesignAnimationEnabled = current.DesignAnimationEnabled;
            Accent = current.Accent;
            FontSize = current.FontSize;
            InterfaceScale = current.InterfaceScale;
            BackupIntervalHours = current.BackupIntervalHours;
            BackupRetentionDays = current.BackupRetentionDays;
            DiceHistoryLimit = current.DiceHistoryLimit;
            DiceAnimationEnabled = current.DiceAnimationEnabled;
            ShareDiagnostics = current.ShareDiagnostics;
            OnPropertyChanged(nameof(DiagnosticCode));
            DiagnosticsStatus = !current.ShareDiagnostics
                ? "Обмен выключен. Неотправленная очередь очищается; уже принятые данные удаляются по сроку хранения."
                : _diagnostics.IsConfigured
                    ? "Отправка работает в фоне. Данные накапливаются только после согласия."
                    : "В этой сборке адрес сервера ещё не настроен; отправка недоступна.";
        }
        finally
        {
            _isApplyingExternalUpdate = false;
        }
    }

    private void Persist(Action<AppSettings> modify)
    {
        if (_isApplyingExternalUpdate)
        {
            return;
        }

        _ = ApplyAsync(modify);
    }

    private async Task ApplyAsync(Action<AppSettings> modify)
    {
        try
        {
            await _settings.UpdateAsync(modify).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            UiLog.SettingsUpdateFailed(_logger, exception);
            _notifications.Show("Не удалось сохранить параметры приложения", NotificationKind.Error);
        }
    }

    /// <summary>
    /// Вариант выбора акцентного цвета.
    /// </summary>
    /// <param name="Value">Акцентный цвет.</param>
    /// <param name="Title">Отображаемое название.</param>
    public sealed record AccentOption(AccentColor Value, string Title);
}
