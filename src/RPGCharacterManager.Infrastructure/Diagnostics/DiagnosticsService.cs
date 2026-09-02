using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Core.Abstractions.Distribution;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Infrastructure.Distribution;
using RPGCharacterManager.Shared.Results;

namespace RPGCharacterManager.Infrastructure.Diagnostics;

/// <summary>
/// Ограниченная очередь добровольной диагностики. Сеть работает в фоне;
/// файлы содержат только разрешённые числовые счётчики и технические коды.
/// </summary>
public sealed class DiagnosticsService : IDiagnosticsService, IDisposable
{
    private const int MaximumBatches = 64;
    private const int MaximumSamples = 128;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly object _fileGate = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource _consent = new();
    private readonly HttpClient _http;
    private readonly string _path;
    private readonly string? _endpoint;
    private readonly string _version;
    private readonly List<QueuedDiagnostics> _batches = [];
    private readonly Task? _worker;
    private string? _id;
    private int _revision;
    private bool _dirty;
    private bool _disposed;

    /// <summary>Создаёт службу; до явного согласия ничего не собирается и не отправляется.</summary>
    /// <param name="paths">Каталог данных пользователя.</param>
    /// <param name="options">Настройки существующего серверного обработчика.</param>
    public DiagnosticsService(IAppPathService paths, IOptions<DistributionOptions> options)
        : this(Path.Combine(paths.DataDirectory, "diagnostics-outbox.json"),
            options.Value.FeedbackEndpoint, new HttpClient { Timeout = TimeSpan.FromSeconds(15) },
            typeof(DiagnosticsService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0", true)
    {
    }

    internal DiagnosticsService(string path, string? endpoint, HttpClient http, string version, bool startWorker)
    {
        _path = path;
        _endpoint = endpoint;
        _http = http;
        _version = version;
        if (startWorker) _worker = Task.Run(WorkAsync);
    }

    /// <inheritdoc />
    public bool IsConfigured => Uri.TryCreate(_endpoint, UriKind.Absolute, out var uri) && uri.Scheme == "https";

    /// <inheritdoc />
    public string? DiagnosticId { get { lock (_gate) return _id; } }

    /// <inheritdoc />
    public int PendingBatches { get { lock (_gate) return _batches.Count; } }

    /// <inheritdoc />
    public void SetConsent(string? diagnosticId)
    {
        var next = DiagnosticsValidation.IsId(diagnosticId) ? diagnosticId : null;
        lock (_gate)
        {
            if (_disposed) return;
            if (_id == next && next is not null) return;
            _id = next;
            _consent.Cancel();
            _consent.Dispose();
            _consent = new CancellationTokenSource();
            _batches.Clear();
            _revision++;
            _dirty = true;
            if (next is not null) LoadExisting(next);
        }
        // Отказ немедленно удаляет неотправленный файл. Согласие не загружает
        // прежний журнал кубов: учитываются лишь новые события после включения.
        Persist();
        if (next is not null) Enqueue(next, [new DiagnosticSample("session")]);
    }

    /// <inheritdoc />
    public void RecordRoll(RollOutcome outcome)
    {
        var consentId = DiagnosticId;
        if (consentId is null) return;
        // Ошибка диагностики никогда не меняет исход успешного броска.
        try
        {
            var count = outcome.Attempts.Sum(attempt => (long)attempt.Dice.Count);
            if (count == 0) return;
            if (count > 10000) { Enqueue(consentId, [new DiagnosticSample("dropped")]); return; }
            var samples = outcome.Attempts.SelectMany(attempt => attempt.Dice.Select(die =>
                    new DiagnosticSample("dice", (int)outcome.Mode, die.Sides, die.Value, attempt.IsChosen)))
                .GroupBy(sample => sample)
                .Select(group => group.Key with { Count = group.LongCount() })
                .Prepend(new DiagnosticSample("roll"))
                .ToList();
            Enqueue(consentId, samples.All(DiagnosticsValidation.IsValidSample)
                ? samples : [new DiagnosticSample("dropped")]);
        }
        catch (Exception) { /* Не журналируем: иначе диагностика могла бы вызвать саму себя. */ }
    }

    /// <inheritdoc />
    public void RecordError(string component, int eventId, string severity, Exception? exception)
    {
        var consentId = DiagnosticId;
        if (consentId is null || !DiagnosticsValidation.IsComponent(component)) return;
        if (severity is not ("Warning" or "Error" or "Critical")) return;
        var fault = exception switch
        {
            null => "none",
            UnauthorizedAccessException => "access",
            IOException => "io",
            HttpRequestException => "network",
            TimeoutException => "timeout",
            OperationCanceledException => "cancelled",
            ArgumentException => "argument",
            InvalidOperationException => "state",
            _ => "other",
        };
        Enqueue(consentId, [new DiagnosticSample("error", Component: component, Code: eventId, Severity: severity, Fault: fault)]);
    }

    private void Enqueue(string consentId, IReadOnlyList<DiagnosticSample> samples)
    {
        lock (_gate)
        {
            if (_disposed || _id is null || _id != consentId) return;
            var day = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var sample in samples)
            {
                var tail = _batches.LastOrDefault();
                if (tail is null || tail.Attempted || tail.Payload.Day != day || tail.Payload.Samples.Count >= MaximumSamples)
                {
                    if (_batches.Count >= MaximumBatches) break;
                    tail = new QueuedDiagnostics(new DiagnosticBatch(Guid.NewGuid().ToString("N"), _id,
                        _version, PlatformName(), day, []));
                    _batches.Add(tail);
                }
                var index = tail.Payload.Samples.FindIndex(existing => existing with { Count = 1 } == sample with { Count = 1 });
                if (index >= 0 && tail.Payload.Samples[index].Count + sample.Count <= 1000000)
                    tail.Payload.Samples[index] = sample with { Count = tail.Payload.Samples[index].Count + sample.Count };
                else tail.Payload.Samples.Add(sample);
            }
            _revision++;
            _dirty = true;
        }
    }

    /// <inheritdoc />
    public async Task<Result> SendNowAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConfigured) return Result.Failure("Сервер диагностики не настроен в этой сборке.");
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            for (var index = 0; index < 4; index++)
            {
                DiagnosticBatch batch;
                CancellationToken consentToken;
                lock (_gate)
                {
                    if (_id is null || _disposed) return Result.Failure("Обмен диагностикой выключен.");
                    RemoveExpired();
                    if (_batches.Count == 0) return Result.Success();
                    _batches[0] = _batches[0] with { Attempted = true };
                    batch = _batches[0].Payload;
                    consentToken = _consent.Token;
                    _dirty = true;
                    _revision++;
                }
                // Сначала сохраняем неизменяемый batchId; повтор при потере ответа
                // сервер узнаёт по нему и не прибавляет счётчики ещё раз.
                if (!Persist()) return Result.Failure("Не удалось сохранить очередь диагностики. Отправка отложена.");
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, consentToken, _lifetime.Token);
                try
                {
                    using var response = await _http.PostAsJsonAsync(_endpoint, batch, JsonOptions, linked.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode) return Result.Failure("Сервер временно недоступен. Данные остаются в очереди.");
                    await response.Content.LoadIntoBufferAsync(4096).ConfigureAwait(false);
                    var ack = await response.Content.ReadFromJsonAsync<DiagnosticsAck>(JsonOptions, linked.Token).ConfigureAwait(false);
                    if (ack?.Ok != true || ack.BatchId != batch.BatchId)
                        return Result.Failure("Сервер не подтвердил приём диагностики. Повтор будет выполнен позже.");
                    lock (_gate)
                    {
                        if (_id == batch.InstallationId)
                        {
                            _batches.RemoveAll(item => item.Payload.BatchId == batch.BatchId);
                            _revision++;
                            _dirty = true;
                        }
                    }
                    Persist();
                }
                catch (OperationCanceledException)
                {
                    return Result.Failure("Отправка остановлена или соединение не ответило вовремя.");
                }
                catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException)
                {
                    return Result.Failure("Не удалось отправить диагностику. При наличии согласия приложение повторит попытку позже.");
                }
            }
            return Result.Success();
        }
        finally { _sendLock.Release(); }
    }

    internal bool Persist()
    {
        lock (_fileGate)
        {
            string? json;
            int revision;
            lock (_gate)
            {
                if (!_dirty) return true;
                revision = _revision;
                json = _id is null ? null : JsonSerializer.Serialize(new DiagnosticsOutbox(_id, _batches), JsonOptions);
            }
            try
            {
                if (json is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    File.WriteAllText(_path + ".tmp", json);
                }
                lock (_gate)
                {
                    if (_revision != revision)
                    {
                        File.Delete(_path + ".tmp");
                        return false;
                    }
                    if (json is null)
                    {
                        File.Delete(_path);
                        File.Delete(_path + ".tmp");
                    }
                    else File.Move(_path + ".tmp", _path, true);
                    _dirty = false;
                }
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private void LoadExisting(string id)
    {
        try
        {
            if (!File.Exists(_path) || new FileInfo(_path).Length > 4 * 1024 * 1024) return;
            var saved = JsonSerializer.Deserialize<DiagnosticsOutbox>(File.ReadAllText(_path), JsonOptions);
            if (saved?.InstallationId != id || saved.Batches.Count > MaximumBatches) return;
            // Прочитанные локальные данные тоже проверяются: повреждённый или
            // отредактированный вручную файл не должен пересылать произвольный текст.
            foreach (var item in saved.Batches)
                if (item.Payload.InstallationId == id && DiagnosticsValidation.IsValid(item.Payload)) _batches.Add(item);
            RemoveExpired();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NullReferenceException)
        { /* Повреждённая очередь не препятствует запуску. */ }
    }

    private void RemoveExpired()
    {
        var cutoff = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
        var removed = _batches.RemoveAll(item => !DateOnly.TryParseExact(item.Payload.Day, "yyyy-MM-dd", out var day) || day < cutoff);
        if (removed > 0) { _revision++; _dirty = true; }
    }

    private async Task WorkAsync()
    {
        var nextSend = DateTime.UtcNow.AddSeconds(20);
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), _lifetime.Token).ConfigureAwait(false);
                Persist();
                if (DiagnosticId is not null && DateTime.UtcNow >= nextSend)
                {
                    var result = await SendNowAsync(_lifetime.Token).ConfigureAwait(false);
                    nextSend = DateTime.UtcNow.AddMinutes(result.IsSuccess ? 1 : 5);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* Диагностика не может завершить приложение или создать цикл журналирования. */ }
    }

    private static string PlatformName() => OperatingSystem.IsWindows()
        ? RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "Windows-x64", Architecture.X86 => "Windows-x86",
            Architecture.Arm64 => "Windows-arm64", _ => "Other",
        }
        : "Other";

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _lifetime.Cancel();
        _consent.Cancel();
        Persist();
        _http.Dispose();
        // Не блокируем закрытие ожиданием сети. Task обрабатывает отмену сам.
        GC.KeepAlive(_worker);
    }

    private sealed record DiagnosticsAck(bool Ok, string? BatchId);
}
