using RPGCharacterManager.Shared;

namespace RPGCharacterManager.Core.Models.Settings;

/// <summary>
/// Пользовательские настройки приложения.
/// Соответствует таблице <c>Settings</c> из документа 004_База_данных.md
/// и сохраняется в файле настроек профиля пользователя.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Минимально допустимый масштаб интерфейса.</summary>
    public const double MinimumInterfaceScale = 0.75;

    /// <summary>Максимально допустимый масштаб интерфейса.</summary>
    public const double MaximumInterfaceScale = 2.0;

    /// <summary>Минимально допустимый базовый размер шрифта в пикселях.</summary>
    public const double MinimumFontSize = 10.0;

    /// <summary>Максимально допустимый базовый размер шрифта в пикселях.</summary>
    public const double MaximumFontSize = 24.0;

    /// <summary>Базовый размер шрифта по умолчанию в пикселях.</summary>
    public const double DefaultFontSize = 14.0;


    /// <summary>Интервал создания резервных копий по умолчанию в часах.</summary>
    public const int DefaultBackupIntervalHours = 24;

    /// <summary>Количество хранимых записей журнала бросков по умолчанию.</summary>
    public const int DefaultDiceHistoryLimit = 500;

    /// <summary>Срок хранения резервных копий по умолчанию в днях.</summary>
    public const int DefaultBackupRetentionDays = 30;

    /// <summary>Режим оформления интерфейса.</summary>
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;

    /// <summary>Дизайн интерфейса. Любой, кроме стандартного, заменяет и режим, и акцент.</summary>
    public AppDesign Design { get; set; } = AppDesign.Standard;

    /// <summary>Движется ли фон дизайна: искры, снег, огонь факелов.</summary>
    public bool DesignAnimationEnabled { get; set; } = true;

    /// <summary>Акцентный цвет интерфейса.</summary>
    public AccentColor Accent { get; set; } = AccentColor.Blue;

    /// <summary>Код языка интерфейса.</summary>
    public string Language { get; set; } = ApplicationConstants.DefaultLanguageCode;

    /// <summary>Базовый размер шрифта интерфейса в пикселях.</summary>
    public double FontSize { get; set; } = DefaultFontSize;

    /// <summary>Дополнительный масштаб интерфейса поверх масштаба Windows.</summary>
    public double InterfaceScale { get; set; } = 1.0;



    /// <summary>Интервал автоматического резервного копирования базы данных в часах.</summary>
    public int BackupIntervalHours { get; set; } = DefaultBackupIntervalHours;

    /// <summary>
    /// Срок хранения резервных копий в днях.
    /// Копии старше указанного срока удаляются командой очистки.
    /// </summary>
    public int BackupRetentionDays { get; set; } = DefaultBackupRetentionDays;

    /// <summary>Максимальное количество хранимых записей журнала бросков.</summary>
    public int DiceHistoryLimit { get; set; } = DefaultDiceHistoryLimit;

    /// <summary>
    /// Показывать полёт кубика при броске.
    /// Выключение оставляет только итог: бросок завершается мгновенно.
    /// </summary>
    public bool DiceAnimationEnabled { get; set; } = true;

    /// <summary>Добровольно делиться обезличенной статистикой и кодами ошибок. По умолчанию выключено.</summary>
    public bool ShareDiagnostics { get; set; }

    /// <summary>Случайный код установки, создаваемый только при согласии и сбрасываемый при отказе.</summary>
    public string? DiagnosticId { get; set; }

    /// <summary>Идентификатор игровой системы, выбираемой по умолчанию.</summary>
    public Guid? DefaultGameSystemId { get; set; }

    /// <summary>Имя рабочего пространства, открываемого при запуске.</summary>
    public string? DefaultWorkspace { get; set; }

    /// <summary>
    /// Создаёт независимую копию настроек.
    /// Используется для редактирования настроек с возможностью отмены.
    /// </summary>
    /// <returns>Копия текущих настроек.</returns>
    public AppSettings Clone() => new()
    {
        Theme = Theme,
        Design = Design,
        DesignAnimationEnabled = DesignAnimationEnabled,
        Accent = Accent,
        Language = Language,
        FontSize = FontSize,
        InterfaceScale = InterfaceScale,
        BackupIntervalHours = BackupIntervalHours,
        BackupRetentionDays = BackupRetentionDays,
        DiceHistoryLimit = DiceHistoryLimit,
        DiceAnimationEnabled = DiceAnimationEnabled,
        ShareDiagnostics = ShareDiagnostics,
        DiagnosticId = DiagnosticId,
        DefaultGameSystemId = DefaultGameSystemId,
        DefaultWorkspace = DefaultWorkspace,
    };

    /// <summary>
    /// Приводит значения настроек к допустимым диапазонам.
    /// Вызывается после загрузки файла настроек, который мог быть изменён вручную.
    /// </summary>
    public void Normalize()
    {
        FontSize = Math.Clamp(FontSize, MinimumFontSize, MaximumFontSize);
        InterfaceScale = Math.Clamp(InterfaceScale, MinimumInterfaceScale, MaximumInterfaceScale);
        BackupIntervalHours = Math.Max(1, BackupIntervalHours);
        BackupRetentionDays = Math.Max(1, BackupRetentionDays);
        DiceHistoryLimit = Math.Max(0, DiceHistoryLimit);

        if (!ShareDiagnostics || !Guid.TryParseExact(DiagnosticId, "N", out var diagnosticGuid) || diagnosticGuid == Guid.Empty)
        {
            ShareDiagnostics = false;
            DiagnosticId = null;
        }

        if (!Enum.IsDefined(Design))
        {
            Design = AppDesign.Standard;
        }

        if (string.IsNullOrWhiteSpace(Language))
        {
            Language = ApplicationConstants.DefaultLanguageCode;
        }
    }
}
