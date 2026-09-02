using System.Net;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RPGCharacterManager.Core.Abstractions.Dice;
using RPGCharacterManager.Core.Abstractions.Distribution;
using RPGCharacterManager.Core.Abstractions.Infrastructure;
using RPGCharacterManager.Core.Models.Settings;
using RPGCharacterManager.Infrastructure;
using RPGCharacterManager.Infrastructure.Diagnostics;
using RPGCharacterManager.Infrastructure.Events;
using RPGCharacterManager.Infrastructure.Settings;
using RPGCharacterManager.Dice;
using RPGCharacterManager.Tests.Characters;
using RPGCharacterManager.Tests.Dice;

namespace RPGCharacterManager.Tests.Infrastructure;

public sealed class DiagnosticsServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rpg-diagnostics-tests", Guid.NewGuid().ToString("N"));
    private string QueuePath => Path.Combine(_root, "outbox.json");
    private const string Id = "123456781234123412341234567890ab";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly List<DiagnosticsService> _services = [];

    private DiagnosticsService Create(Handler handler, string? endpoint = "https://example.test/diagnostics")
    {
        var service = new DiagnosticsService(QueuePath, endpoint, new HttpClient(handler), "1.6.0", false);
        _services.Add(service);
        return service;
    }

    private static RollOutcome Roll() => new(Guid.NewGuid(), "PRIVATE_CHARACTER_NAME", "PRIVATE_FORMULA",
        RollMode.Advantage, 20, [new(1, [new(20, 1)], false), new(20, [new(20, 20)], true)],
        DateTimeOffset.UtcNow, true, Guid.NewGuid());

    [Fact]
    public async Task DefaultOff_DoesNotCollectPersistOrSend()
    {
        var handler = new Handler();
        var service = Create(handler);
        service.SetConsent(null);
        service.RecordRoll(Roll());
        service.RecordError("RPGCharacterManager.Test", 4, "Error", new IOException("PRIVATE_PATH"));
        await service.SendNowAsync();
        service.Persist();
        Assert.Empty(handler.Bodies);
        Assert.Equal(0, service.PendingBatches);
        Assert.False(File.Exists(QueuePath));
        Assert.Null(service.DiagnosticId);
        Assert.False(new AppSettings().ShareDiagnostics);
    }

    [Fact]
    public async Task Consent_SendsBothAttempts_WithoutAnyPrivateText()
    {
        var handler = new Handler();
        var service = Create(handler);
        service.SetConsent(Id);
        service.RecordRoll(Roll());
        using var provider = new DiagnosticsLoggerProvider(service);
        var logger = provider.CreateLogger("RPGCharacterManager.Test");
        logger.Log(LogLevel.Error, new EventId(45, "PRIVATE_EVENT_NAME"), "PRIVATE_STATE",
            new IOException("PRIVATE_FILE_PATH"), (_, _) => throw new InvalidOperationException("Formatter must never run"));
        logger.Log(LogLevel.Information, new EventId(0), "PRIVATE_INFORMATION", null,
            (_, _) => throw new InvalidOperationException("Formatter must never run"));
        var result = await service.SendNowAsync();
        Assert.True(result.IsSuccess);
        var body = Assert.Single(handler.Bodies);
        Assert.DoesNotContain("PRIVATE", body);
        var batch = JsonSerializer.Deserialize<DiagnosticBatch>(body, Json)!;
        Assert.Equal(Id, batch.InstallationId);
        Assert.Equal(1, batch.Schema);
        Assert.Equal("1.6.0", batch.Version);
        Assert.True(DiagnosticsValidation.IsValid(batch));
        var dice = batch.Samples.Where(s => s.Kind == "dice").ToList();
        Assert.Equal(2, dice.Count);
        Assert.Contains(dice, s => s.Face == 1 && !s.Selected && s.Mode == 1);
        Assert.Contains(dice, s => s.Face == 20 && s.Selected && s.Mode == 1);
        Assert.Contains(batch.Samples, s => s.Kind == "error" && s.Code == 45 && s.Fault == "io");
        Assert.Equal(0, service.PendingBatches);
    }

    [Fact]
    public async Task Retry_ReusesImmutableBatch_AfterLostAcknowledgement()
    {
        var handler = new Handler { Fail = true };
        var service = Create(handler);
        service.SetConsent(Id);
        service.RecordRoll(Roll());
        Assert.False((await service.SendNowAsync()).IsSuccess);
        service.RecordRoll(Roll());
        handler.Fail = false;
        Assert.True((await service.SendNowAsync()).IsSuccess);
        Assert.Equal(3, handler.Bodies.Count);
        Assert.Equal(handler.Bodies[0], handler.Bodies[1]);
        Assert.NotEqual(ReadBatch(handler.Bodies[0]).BatchId, ReadBatch(handler.Bodies[2]).BatchId);
    }

    [Fact]
    public async Task Restart_RestoresQueueForSameConsentOnly()
    {
        var offline = new Handler { Fail = true };
        var first = Create(offline);
        first.SetConsent(Id);
        first.RecordRoll(Roll());
        await first.SendNowAsync();
        first.Dispose();
        var online = new Handler();
        var second = Create(online);
        second.SetConsent(Id);
        await second.SendNowAsync();
        Assert.Equal(offline.Bodies[0], online.Bodies[0]);
        second.SetConsent(null);
        Assert.False(File.Exists(QueuePath));
        Assert.Equal(0, second.PendingBatches);
        second.SetConsent("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        await second.SendNowAsync();
        Assert.DoesNotContain(ReadBatch(online.Bodies.Last()).Samples, s => s.Kind == "dice");
    }

    [Fact]
    public async Task Disable_CancelsInFlightAndClearsQueue()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new Handler { Custom = async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }};
        var service = Create(handler);
        service.SetConsent(Id);
        var sending = service.SendNowAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        service.SetConsent(null);
        Assert.False((await sending.WaitAsync(TimeSpan.FromSeconds(5))).IsSuccess);
        Assert.False(File.Exists(QueuePath));
        Assert.Equal(0, service.PendingBatches);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{\"installationId\":\"123456781234123412341234567890ab\",\"batches\":null}")]
    [InlineData("{\"installationId\":\"123456781234123412341234567890ab\",\"batches\":[null]}")]
    public void CorruptQueue_DoesNotPreventStartup(string content)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(QueuePath, content);
        var service = Create(new Handler());
        service.SetConsent(Id);
        Assert.Equal(1, service.PendingBatches); // new session only
    }

    [Fact]
    public async Task InvalidOrExpiredSavedData_IsNotUploaded()
    {
        Directory.CreateDirectory(_root);
        var batches = new List<QueuedDiagnostics>
        {
            new(new(Guid.NewGuid().ToString("N"), Id, "1.6.0", "Windows-x64", DateTime.UtcNow.AddDays(-40).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [new("roll")])),
            new(new(Guid.NewGuid().ToString("N"), Id, "PRIVATE_VERSION", "Windows-x64", DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [new("roll")])),
            new(new(Guid.NewGuid().ToString("N"), Id, null!, "Windows-x64", DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [new("roll")])),
        };
        File.WriteAllText(QueuePath, JsonSerializer.Serialize(new DiagnosticsOutbox(Id, batches), Json));
        var handler = new Handler(); var service = Create(handler);
        service.SetConsent(Id); await service.SendNowAsync();
        Assert.Single(ReadBatch(Assert.Single(handler.Bodies)).Samples);
        Assert.DoesNotContain("PRIVATE", handler.Bodies[0]);
    }

    [Fact]
    public void Queue_IsBounded_AndRejectsFreeTextCategories()
    {
        var service = Create(new Handler()); service.SetConsent(Id);
        service.RecordError("PRIVATE_email@example.test", 1, "Error", null);
        for (var i = 0; i < 20000; i++) service.RecordError("RPGCharacterManager.Test", i, "Error", null);
        service.Persist();
        var queue = JsonSerializer.Deserialize<DiagnosticsOutbox>(File.ReadAllText(QueuePath), Json)!;
        Assert.InRange(queue.Batches.Count, 1, 64);
        Assert.All(queue.Batches, b => Assert.InRange(b.Payload.Samples.Count, 1, 128));
        Assert.DoesNotContain("PRIVATE", File.ReadAllText(QueuePath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://example.test")]
    [InlineData("file:///private")]
    public async Task MissingOrUnsafeEndpoint_DoesNotSend(string? endpoint)
    {
        var handler = new Handler(); var service = Create(handler, endpoint);
        service.SetConsent(Id);
        Assert.False((await service.SendNowAsync()).IsSuccess);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task WrongAcknowledgement_DoesNotRemoveBatch()
    {
        var handler = new Handler { Custom = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = JsonContent.Create(new { ok = true, batchId = "wrong" }) }) };
        var service = Create(handler); service.SetConsent(Id);
        Assert.False((await service.SendNowAsync()).IsSuccess);
        Assert.Equal(1, service.PendingBatches);
    }

    [Fact]
    public void Settings_ClonePreservesConsent_NormalizeClearsInvalidOrDisabledId()
    {
        var settings = new AppSettings { ShareDiagnostics = true, DiagnosticId = Id };
        var clone = settings.Clone(); clone.Normalize();
        Assert.True(clone.ShareDiagnostics); Assert.Equal(Id, clone.DiagnosticId);
        clone.ShareDiagnostics = false; clone.Normalize(); Assert.Null(clone.DiagnosticId);
        settings.DiagnosticId = "invalid"; settings.Normalize();
        Assert.False(settings.ShareDiagnostics); Assert.Null(settings.DiagnosticId);
    }

    private static DiagnosticBatch ReadBatch(string body) => JsonSerializer.Deserialize<DiagnosticBatch>(body, Json)!;

    [Fact]
    public void DependencyInjection_LoggerAndDiagnosticsResolveWithoutCycle()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppPathService>(new Paths(_root));
        services.AddLogging();
        services.AddInfrastructure(new EmptyConfiguration());
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<ILoggerFactory>().CreateLogger("RPGCharacterManager.Test"));
        Assert.Null(provider.GetRequiredService<IDiagnosticsService>().DiagnosticId);
        Assert.NotNull(provider.GetRequiredService<DiagnosticsCoordinator>());
        Assert.False(File.Exists(Path.Combine(_root, "diagnostics-outbox.json")));
    }

    [Fact]
    public async Task SettingsAndCoordinator_PersistConsent_AndRevokeOnChange()
    {
        var paths = new Paths(_root);
        var events = new InMemoryEventBus(NullLogger<InMemoryEventBus>.Instance);
        using var settings = new JsonSettingsService(paths, events, NullLogger<JsonSettingsService>.Instance);
        await settings.LoadAsync();
        var service = Create(new Handler());
        using var coordinator = new DiagnosticsCoordinator(settings, events, service);
        await settings.UpdateAsync(s => { s.ShareDiagnostics = true; s.DiagnosticId = Id; });
        Assert.Equal(Id, service.DiagnosticId);
        using var reload = new JsonSettingsService(paths, events, NullLogger<JsonSettingsService>.Instance);
        await reload.LoadAsync();
        Assert.True(reload.Current.ShareDiagnostics); Assert.Equal(Id, reload.Current.DiagnosticId);
        await settings.UpdateAsync(s => { s.ShareDiagnostics = false; });
        Assert.Null(service.DiagnosticId); Assert.False(File.Exists(QueuePath));
        await reload.LoadAsync();
        Assert.False(reload.Current.ShareDiagnostics); Assert.Null(reload.Current.DiagnosticId);
    }

    [Fact]
    public async Task DiceIntegration_RecordsOnlyNewSuccessfulRolls()
    {
        await using var characters = await CharacterTestContext.CreateAsync();
        var handler = new Handler(); var diagnostics = Create(handler);
        var dice = new DiceService(characters.ContextFactory, characters.Builder, characters.Formulas,
            new SequenceRandomSource(1, 20), new FixedSettingsService(new AppSettings()), NullLogger<DiceService>.Instance, diagnostics);
        Assert.True((await dice.RollAsync(new RollRequest("1d20"))).IsSuccess);
        diagnostics.SetConsent(Id);
        Assert.True((await dice.RollAsync(new RollRequest("1d20", RollMode.Advantage, "PRIVATE_TITLE"))).IsSuccess);
        Assert.False((await dice.RollAsync(new RollRequest("BAD_EXPRESSION"))).IsSuccess);
        await diagnostics.SendNowAsync();
        var batch = ReadBatch(Assert.Single(handler.Bodies));
        Assert.Equal(1, batch.Samples.Where(s => s.Kind == "roll").Sum(s => s.Count));
        Assert.Equal(2, batch.Samples.Where(s => s.Kind == "dice").Sum(s => s.Count));
        Assert.DoesNotContain("PRIVATE", handler.Bodies[0]);
    }

    private sealed class Paths(string root) : IAppPathService
    {
        public string DataDirectory => root;
        public string LogsDirectory => Path.Combine(root, "logs");
        public string BackupsDirectory => Path.Combine(root, "backups");
        public string ContentDirectory => Path.Combine(root, "content");
        public string DatabaseFilePath => Path.Combine(root, "data.db");
        public string SettingsFilePath => Path.Combine(root, "settings.json");
        public void EnsureDirectoriesExist() => Directory.CreateDirectory(root);
    }

    private sealed class EmptyConfiguration : IConfigurationSection
    {
        public string Key => string.Empty;
        public string Path => string.Empty;
        public string? Value { get; set; }
        public string? this[string key] { get => null; set { } }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IConfigurationSection GetSection(string key) => this;
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() =>
            new Microsoft.Extensions.Primitives.CancellationChangeToken(CancellationToken.None);
    }

    private sealed class Handler : HttpMessageHandler
    {
        internal List<string> Bodies { get; } = [];
        internal bool Fail { get; set; }
        internal Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? Custom { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken); Bodies.Add(body);
            if (Custom is not null) return await Custom(request, cancellationToken);
            if (Fail) throw new HttpRequestException("offline");
            return new HttpResponseMessage(HttpStatusCode.OK)
            { Content = JsonContent.Create(new { ok = true, batchId = ReadBatch(body).BatchId }) };
        }
    }

    public void Dispose()
    {
        foreach (var service in _services) service.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
