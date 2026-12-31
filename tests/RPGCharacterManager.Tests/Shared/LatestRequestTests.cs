using RPGCharacterManager.UI.Services;

namespace RPGCharacterManager.Tests.Shared;

/// <summary>
/// Проверка фонового чтения: побеждает последний запрос, а не последний ответ.
/// </summary>
public sealed class LatestRequestTests
{
    [Fact]
    public async Task УстаревшийОтвет_Отбрасывается_ДажеЕслиПришёлПозже()
    {
        var request = new LatestRequest();
        var slow = new TaskCompletionSource<string>();
        var started = new TaskCompletionSource();
        var isCancelled = false;

        var first = request.ReadAsync(
            token =>
            {
                token.Register(() => isCancelled = true);
                started.SetResult();
                return slow.Task;
            },
            CancellationToken.None);

        // Первое чтение должно начаться, иначе отменится ещё не запущенным.
        await started.Task;

        var second = await request.ReadAsync(_ => Task.FromResult("новый"), CancellationToken.None);
        slow.SetResult("старый");

        Assert.Equal("новый", second);
        Assert.Null(await first);
        Assert.True(isCancelled);
        Assert.False(request.IsRunning);
    }

    [Fact]
    public async Task Чтение_НеЗанимаетВызвавшийПоток()
    {
        var request = new LatestRequest();
        using var gate = new ManualResetEventSlim();

        var reading = request.ReadAsync(
            _ =>
            {
                // Так ведёт себя SQLite: работа идёт синхронно до самого ответа.
                gate.Wait(TimeSpan.FromSeconds(10));
                return Task.FromResult("ответ");
            },
            CancellationToken.None);

        Assert.False(reading.IsCompleted);
        Assert.True(request.IsRunning);

        gate.Set();
        Assert.Equal("ответ", await reading);
    }

    [Fact]
    public async Task ОтменаИОшибка_ДоходятДоВызвавшего()
    {
        var request = new LatestRequest();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => request.ReadAsync(_ => Task.FromResult("ответ"), source.Token));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => request.ReadAsync<string>(_ => throw new InvalidOperationException(), CancellationToken.None));

        Assert.False(request.IsRunning);
    }
}
