using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RPGCharacterManager.Core.Abstractions.Data;
using RPGCharacterManager.Core.Abstractions.Engine;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Core.Abstractions.Presentation;
using RPGCharacterManager.Shared;
using RPGCharacterManager.Shared.Guards;

namespace RPGCharacterManager.UI.ViewModels.Documents;

/// <summary>
/// Сведения о приложении в настройках: состояние хранилища данных и движка вычислений.
/// </summary>
public sealed partial class AboutViewModel : ViewModelBase
{
    private const double BytesInKilobyte = 1024.0;
    private const double BytesInMegabyte = BytesInKilobyte * BytesInKilobyte;

    private readonly IAppPathService _paths;
    private readonly IDatabaseService _database;
    private readonly IBackgroundTaskService _backgroundTasks;
    private readonly IFormulaEngine _formulaEngine;

    [ObservableProperty]
    private string _databaseStateText = "Состояние не проверялось";

    [ObservableProperty]
    private bool _isDatabaseAvailable;

    [ObservableProperty]
    private string _databaseSizeText = "—";

    [ObservableProperty]
    private string _logFilesText = "—";

    [ObservableProperty]
    private string _formulaEngineText = "—";

    [ObservableProperty]
    private string _formulaFunctionsText = "—";

    /// <summary>
    /// Создаёт модель представления документа обзора.
    /// </summary>
    /// <param name="paths">Служба путей пользовательских данных.</param>
    /// <param name="database">Служба обслуживания базы данных.</param>
    /// <param name="backgroundTasks">Служба фоновых задач.</param>
    /// <param name="formulaEngine">Единый движок вычислений.</param>
    public AboutViewModel(
        IAppPathService paths,
        IDatabaseService database,
        IBackgroundTaskService backgroundTasks,
        IFormulaEngine formulaEngine)
    {
        _paths = Guard.NotNull(paths);
        _database = Guard.NotNull(database);
        _backgroundTasks = Guard.NotNull(backgroundTasks);
        _formulaEngine = Guard.NotNull(formulaEngine);
    }

    /// <summary>Версия среды выполнения .NET.</summary>
    public string RuntimeText { get; } = Environment.Version.ToString();

    /// <summary>Путь к файлу базы данных.</summary>
    public string DatabaseFilePath => _paths.DatabaseFilePath;

    /// <summary>Каталог резервных копий.</summary>
    public string BackupsDirectory => _paths.BackupsDirectory;

    /// <summary>Каталог пользовательского контента.</summary>
    public string ContentDirectory => _paths.ContentDirectory;

    /// <summary>
    /// Обновляет сведения о состоянии хранилища данных.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Задача, завершающаяся после обновления сведений.</returns>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        // Проверка выполняется как фоновая задача: обращение к файловой системе
        // и базе данных не должно задерживать поток интерфейса.
        var isAvailable = await _backgroundTasks
            .RunAsync(
                "Проверка состояния хранилища",
                token => _database.CanConnectAsync(token),
                cancellationToken)
            .ConfigureAwait(true);

        IsDatabaseAvailable = isAvailable;
        DatabaseStateText = isAvailable
            ? "Соединение установлено"
            : "База данных недоступна";

        DatabaseSizeText = FormatFileSize(_paths.DatabaseFilePath);
        LogFilesText = FormatLogSummary(_paths.LogsDirectory);

        RefreshFormulaEngineState();
    }

    /// <summary>
    /// Выполняет проверочное вычисление и показывает состав доступных функций.
    /// Проверка подтверждает, что движок формул подключён и работает.
    /// </summary>
    private void RefreshFormulaEngineState()
    {
        const string SelfCheckExpression = "ОкруглитьВниз((Сила - 10) / 2) + Максимум(1; Уровень)";

        var context = new SelfCheckContext();
        var result = _formulaEngine.Evaluate(SelfCheckExpression, context);

        FormulaEngineText = result.IsSuccess
            ? $"{SelfCheckExpression} = {result.Value.AsText()}"
            : $"Ошибка: {result.Error}";

        var names = _formulaEngine.Functions
            .Select(function => function.Name)
            .OrderBy(name => name, StringComparer.CurrentCulture);

        FormulaFunctionsText = string.Create(
            CultureInfo.CurrentCulture,
            $"Доступно функций: {_formulaEngine.Functions.Count} — {string.Join(", ", names)}");
    }

    /// <summary>
    /// Значения переменных для проверочного вычисления.
    /// </summary>
    private sealed class SelfCheckContext : IFormulaContext
    {
        private const double Strength = 18;
        private const double Level = 5;

        /// <inheritdoc />
        public bool TryGetVariable(string name, out FormulaValue value)
        {
            switch (name)
            {
                case "Сила":
                    value = FormulaValue.FromNumber(Strength);
                    return true;

                case "Уровень":
                    value = FormulaValue.FromNumber(Level);
                    return true;

                default:
                    value = default;
                    return false;
            }
        }
    }

    private static string FormatFileSize(string path)
    {
        if (!File.Exists(path))
        {
            return "Файл ещё не создан";
        }

        var bytes = new FileInfo(path).Length;

        return bytes >= BytesInMegabyte
            ? string.Create(CultureInfo.CurrentCulture, $"{bytes / BytesInMegabyte:F2} МБ")
            : string.Create(CultureInfo.CurrentCulture, $"{bytes / BytesInKilobyte:F1} КБ");
    }

    private static string FormatLogSummary(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return "Каталог журналов ещё не создан";
        }

        var files = Directory.GetFiles(directory, "*.log");
        if (files.Length == 0)
        {
            return "Файлов журнала нет";
        }

        var totalBytes = files.Sum(file => new FileInfo(file).Length);

        return string.Create(
            CultureInfo.CurrentCulture,
            $"Файлов: {files.Length}, общий объём: {totalBytes / BytesInKilobyte:F1} КБ");
    }
}
