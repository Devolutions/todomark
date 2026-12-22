namespace Devolutions.Todomark.Sync;

using System;
using System.Threading;
using System.Threading.Tasks;

// When to sync, so the user never presses a button and the provider sees few calls:
// typing saves to disk only; a quiet moment after an edit pushes; leaving the window or closing pushes at once;
// coming back pulls before the first click; while the window is in front a cheap check runs now and then; in the
// background less often; when the user is away or the device sleeps, nothing.
public sealed record SyncRhythm(TimeSpan PushDelay, TimeSpan ActiveCheck, TimeSpan? BackgroundCheck)
{
    public static SyncRhythm Desktop { get; } = new(TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));

    // A phone can be put away any second: push sooner, and leave background work to the OS.
    public static SyncRhythm Mobile { get; } = new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1), null);
}

public enum SyncActivity
{
    // The window is in front.
    Active,

    // Minimized, in the tray, or another app in front.
    Background,

    // The user is away (idle) or the device sleeps.
    Away,
}

public sealed class SyncScheduler : IDisposable
{
    private readonly Func<CancellationToken, Task> sync;
    private readonly TimeProvider time;
    private readonly SyncRhythm rhythm;
    private readonly object sync_lock = new();
    private readonly CancellationTokenSource stopping = new();
    private ITimer? timer;
    private SyncActivity activity = SyncActivity.Active;
    private DateTimeOffset? editedAt;
    private DateTimeOffset lastSync;
    private Task running = Task.CompletedTask;
    private bool again;
    private bool busy;
    private DateTimeOffset? pausedUntil;

    public SyncScheduler(Func<CancellationToken, Task> sync, TimeProvider time, SyncRhythm rhythm)
    {
        this.sync = sync;
        this.time = time;
        this.rhythm = rhythm;
        lastSync = time.GetUtcNow();
    }

    // Raised after each run, with the error if it failed (shown by the app's status chip).
    public event Action<Exception?>? Ran;

    public SyncActivity Activity => activity;

    // The run under way, or the last one.
    internal Task Running
    {
        get
        {
            lock (sync_lock)
            {
                return running;
            }
        }
    }

    // The app opened: pull before the user starts.
    public void Start() => Now();

    // A sheet was saved to disk.
    public void Edited()
    {
        lock (sync_lock)
        {
            editedAt = time.GetUtcNow();
            Plan();
        }
    }

    public void SetActivity(SyncActivity value)
    {
        SyncActivity before;
        lock (sync_lock)
        {
            before = activity;
            activity = value;
            Plan();
        }

        // Leaving: send what waits. Coming back: fetch what changed.
        if (value != before && (value == SyncActivity.Active || editedAt is not null))
        {
            Now();
        }
    }

    // Network back, device woke up, or the user asked.
    public void Now()
    {
        lock (sync_lock)
        {
            if (Paused())
            {
                // Asked during a rate-limit pause: it runs when the pause ends, not now.
                editedAt ??= time.GetUtcNow();
                Plan();
                return;
            }

            if (!busy)
            {
                busy = true;
                running = Task.Run(RunAsync);
            }
            else
            {
                again = true;
            }
        }
    }

    // Too many calls: wait until the provider says so.
    public void PauseUntil(DateTimeOffset until)
    {
        lock (sync_lock)
        {
            pausedUntil = until;
            Plan();
        }
    }

    // Closing: push what waits and wait for it.
    public async Task FlushAsync()
    {
        Task current;
        lock (sync_lock)
        {
            current = running;
        }

        await current.ConfigureAwait(false);
        if (editedAt is not null)
        {
            Now();
            lock (sync_lock)
            {
                current = running;
            }

            await current.ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        stopping.Cancel();
        timer?.Dispose();
    }

    private async Task RunAsync()
    {
        while (true)
        {
            lock (sync_lock)
            {
                editedAt = null;
                again = false;
                timer?.Dispose();
                timer = null;
            }

            Exception? error = null;
            try
            {
                await sync(stopping.Token).ConfigureAwait(false);
            }
            catch (SyncRateLimitException limit)
            {
                error = limit;
                lock (sync_lock)
                {
                    pausedUntil = limit.RetryAfter;
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                error = e;
            }

            Ran?.Invoke(error);
            lock (sync_lock)
            {
                lastSync = time.GetUtcNow();
                if (again && Paused())
                {
                    // A run queued meanwhile waits for the pause to end too.
                    editedAt ??= time.GetUtcNow();
                    again = false;
                }

                if (!again)
                {
                    busy = false;
                    Plan();
                    return;
                }
            }
        }
    }

    // Must hold the lock.
    private bool Paused() => pausedUntil is { } until && until > time.GetUtcNow();

    // Must hold the lock. One timer, set for the earliest thing due.
    private void Plan()
    {
        if (busy || stopping.IsCancellationRequested)
        {
            return;
        }

        DateTimeOffset? due = null;
        if (editedAt is { } edited)
        {
            due = edited + rhythm.PushDelay;
        }
        else if (activity == SyncActivity.Active)
        {
            due = lastSync + rhythm.ActiveCheck;
        }
        else if (activity == SyncActivity.Background && rhythm.BackgroundCheck is { } background)
        {
            due = lastSync + background;
        }

        if (due is not null && activity == SyncActivity.Away && editedAt is null)
        {
            due = null;
        }

        if (due is { } wanted && pausedUntil is { } paused && paused > wanted)
        {
            due = paused;
        }

        timer?.Dispose();
        timer = null;
        if (due is { } when)
        {
            var wait = when - time.GetUtcNow();
            timer = time.CreateTimer(_ => Now(), null, wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
        }
    }
}
