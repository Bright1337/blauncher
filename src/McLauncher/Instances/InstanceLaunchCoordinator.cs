namespace McLauncher.Instances;

public sealed record LaunchProgressUpdate(string StatusKey, double? Percent);

public sealed record DownloadProgressState(
    bool IsVisible,
    bool IsRunning,
    string StatusKey,
    double? Percent,
    string? Error)
{
    public static DownloadProgressState Hidden { get; } = new(false, false, string.Empty, null, null);
}

public interface IInstanceGameRunner
{
    Task LaunchAsync(
        InstanceData instance,
        string playerName,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken = default);
}

public sealed class DownloadProgressService
{
    private readonly object _sync = new();
    private DownloadProgressState _state = DownloadProgressState.Hidden;

    public event Action? Changed;

    public DownloadProgressState State
    {
        get
        {
            lock (_sync) return _state;
        }
    }

    internal void Begin() => SetState(new(true, true, "PreparingGame", null, null));

    internal void Report(LaunchProgressUpdate update)
    {
        double? percent = update.Percent is { } value && double.IsFinite(value)
            ? Math.Clamp(value, 0, 100)
            : null;
        SetState(new(true, true, update.StatusKey, percent, null));
    }

    internal void Complete() => SetState(new(true, false, "GameStarted", 100, null));

    internal void Fail(Exception exception) => SetState(new(true, false, "GameLaunchFailed", null, exception.Message));

    public void Dismiss()
    {
        if (State.IsRunning) return;
        SetState(DownloadProgressState.Hidden);
    }

    private void SetState(DownloadProgressState state)
    {
        lock (_sync) _state = state;
        Changed?.Invoke();
    }
}

public sealed class InstanceLaunchCoordinator(
    IInstanceGameRunner gameRunner,
    DownloadProgressService progressService)
{
    private int _isLaunching;

    public bool IsBusy => Volatile.Read(ref _isLaunching) != 0;

    public async Task<bool> LaunchAsync(
        InstanceData instance,
        string playerName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (!OfflinePlayerName.IsValid(playerName)) return false;
        if (Interlocked.CompareExchange(ref _isLaunching, 1, 0) != 0) return false;

        progressService.Begin();
        try
        {
            await gameRunner.LaunchAsync(instance, playerName,
                new InlineProgress<LaunchProgressUpdate>(progressService.Report), cancellationToken);
            progressService.Complete();
            return true;
        }
        catch (Exception exception)
        {
            progressService.Fail(exception);
            return false;
        }
        finally
        {
            Volatile.Write(ref _isLaunching, 0);
        }
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}