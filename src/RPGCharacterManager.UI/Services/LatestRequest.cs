namespace RPGCharacterManager.UI.Services;

/// <summary>
/// Чтение данных в стороне от окна, из которого важен только последний ответ.
///
/// SQLite читает файл синхронно, даже когда вызван асинхронный метод: без отдельного
/// потока окно замирало бы на всё время чтения. Но теперь пользователь успевает
/// изменить отбор раньше, чем придёт ответ, поэтому устаревшее чтение отменяется,
/// а его ответ отбрасывается. Обращаться к объекту следует из потока интерфейса.
/// </summary>
public sealed class LatestRequest
{
    private CancellationTokenSource? _current;

    /// <summary>Чтение ещё идёт.</summary>
    public bool IsRunning => _current is not null;

    /// <summary>
    /// Читает данные в фоне, отменяя предыдущее незавершённое чтение.
    /// </summary>
    /// <typeparam name="T">Вид ответа.</typeparam>
    /// <param name="read">Чтение данных.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Ответ либо <see langword="null"/>, если его сменило более новое чтение.</returns>
    public async Task<T?> ReadAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
        where T : class
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _current?.Cancel();
        _current = source;

        try
        {
            var answer = await Task.Run(() => read(source.Token), source.Token).ConfigureAwait(true);

            return ReferenceEquals(_current, source) ? answer : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_current, source))
            {
                _current = null;
            }
        }
    }
}
