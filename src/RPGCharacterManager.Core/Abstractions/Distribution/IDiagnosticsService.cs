using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Shared.Results;

namespace RPGCharacterManager.Core.Abstractions.Distribution;

/// <summary>Добровольная обезличенная диагностика без содержимого персонажей и журналов.</summary>
public interface IDiagnosticsService
{
    /// <summary>Адрес принимающего сервера настроен.</summary>
    bool IsConfigured { get; }

    /// <summary>Случайный код согласившейся установки; без согласия отсутствует.</summary>
    string? DiagnosticId { get; }

    /// <summary>Число пакетов, ожидающих отправки.</summary>
    int PendingBatches { get; }

    /// <summary>Применяет согласие; null останавливает отправку и очищает очередь.</summary>
    /// <param name="diagnosticId">Случайный код установки либо null.</param>
    void SetConsent(string? diagnosticId);

    /// <summary>Учитывает только грани и результаты всех попыток успешного броска.</summary>
    /// <param name="outcome">Результат; название, формула и персонаж не сохраняются.</param>
    void RecordRoll(RollOutcome outcome);

    /// <summary>Учитывает код ошибки, не вызывая форматирование сообщения.</summary>
    /// <param name="component">Имя класса приложения.</param>
    /// <param name="eventId">Числовой код сообщения.</param>
    /// <param name="severity">Warning, Error или Critical.</param>
    /// <param name="exception">Исключение только для классификации типа.</param>
    void RecordError(string component, int eventId, string severity, Exception? exception);

    /// <summary>Отправляет накопленные пакеты; неуспешные остаются для повторной попытки.</summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Результат отправки.</returns>
    Task<Result> SendNowAsync(CancellationToken cancellationToken = default);
}
