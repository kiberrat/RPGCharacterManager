using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RPGCharacterManager.Core.Abstractions.Presentation;
using RPGCharacterManager.Core.Models.Shell;
using RPGCharacterManager.Shared.Guards;
using RPGCharacterManager.UI.Logging;
using RPGCharacterManager.UI.ViewModels.Shell;

namespace RPGCharacterManager.UI.ViewModels.Documents;

/// <summary>
/// Новая вкладка: пустая страница с плитками разделов, как в браузере.
///
/// Плитка открывает раздел на месте этой же вкладки. Если раздел уже открыт,
/// показывается его вкладка, а новая закрывается: двух одинаковых разделов не бывает.
/// </summary>
public sealed partial class NewTabViewModel : DocumentViewModelBase
{
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialogs;
    private readonly ILogger<NewTabViewModel> _logger;

    /// <summary>
    /// Создаёт новую вкладку.
    /// </summary>
    /// <param name="tabId">Отличает вкладку от других новых вкладок.</param>
    /// <param name="navigation">Служба навигации.</param>
    /// <param name="dialogs">Служба диалоговых окон.</param>
    /// <param name="contributors">Подсистемы, объявляющие свои разделы.</param>
    /// <param name="logger">Журналировщик.</param>
    public NewTabViewModel(
        Guid tabId,
        INavigationService navigation,
        IDialogService dialogs,
        IEnumerable<IShellContributor> contributors,
        ILogger<NewTabViewModel> logger)
        : base(DocumentIds.NewTab, "Новая вкладка")
    {
        TabId = tabId;
        _navigation = Guard.NotNull(navigation);
        _dialogs = Guard.NotNull(dialogs);
        _logger = Guard.NotNull(logger);

        // Плитки собираются из заявок подсистем: новый раздел появляется здесь сам.
        Tiles = Guard.NotNull(contributors)
            .OrderBy(contributor => contributor.Order)
            .SelectMany(contributor => contributor.GetNavigationItems())
            .OrderBy(item => item.Order)
            .Select(item => new NavigationItemViewModel(item))
            .ToList();
    }

    /// <summary>Идентификатор вкладки.</summary>
    public Guid TabId { get; }

    /// <summary>Плитки разделов.</summary>
    public IReadOnlyList<NavigationItemViewModel> Tiles { get; }

    /// <summary>
    /// Открывает раздел на месте этой вкладки.
    /// </summary>
    /// <param name="tile">Нажатая плитка.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Задача, завершающаяся после открытия.</returns>
    [RelayCommand]
    private async Task OpenAsync(NavigationItemViewModel? tile, CancellationToken cancellationToken)
    {
        if (tile is null)
        {
            return;
        }

        try
        {
            var openBefore = _navigation.Documents.ToList();
            var document = await _navigation
                .OpenAsync(tile.DocumentId, null, cancellationToken)
                .ConfigureAwait(true);

            if (!openBefore.Contains(document))
            {
                _navigation.Move(document, _navigation.Documents.IndexOf(this));
            }

            _navigation.Close(this);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            UiLog.DocumentOpenFailed(_logger, exception, tile.DocumentId);

            await _dialogs
                .ShowErrorAsync(
                    "Не удалось открыть раздел",
                    $"Раздел «{tile.Title}» недоступен.",
                    exception.ToString())
                .ConfigureAwait(true);
        }
    }
}
