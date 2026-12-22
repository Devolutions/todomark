namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;

public sealed class SyncSchedulerTests
{
    [Fact]
    public async Task AnEditIsPushedAfterAQuietMomentNotWhileTyping()
    {
        var (time, runs, scheduler) = Create();
        scheduler.Edited();
        await time.AdvanceAsync(TimeSpan.FromSeconds(15));
        scheduler.Edited();
        await time.AdvanceAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(0, runs.Count);

        await time.AdvanceAsync(TimeSpan.FromSeconds(6));
        Assert.Equal(1, runs.Count);
    }

    [Fact]
    public async Task SyncNowWaitsForARateLimitPause()
    {
        var (time, runs, scheduler) = Create();
        scheduler.PauseUntil(time.GetUtcNow() + TimeSpan.FromMinutes(10));
        scheduler.Now();
        await time.AdvanceAsync(TimeSpan.FromMinutes(5));
        Assert.Equal(0, runs.Count);

        await time.AdvanceAsync(TimeSpan.FromMinutes(6));
        Assert.True(runs.Count >= 1);
    }

    [Fact]
    public async Task LeavingTheWindowPushesAtOnceAndComingBackPulls()
    {
        var (time, runs, scheduler) = Create();
        scheduler.Edited();
        scheduler.SetActivity(SyncActivity.Background);
        await time.AdvanceAsync(TimeSpan.Zero);
        Assert.Equal(1, runs.Count);

        scheduler.SetActivity(SyncActivity.Active);
        await time.AdvanceAsync(TimeSpan.Zero);
        Assert.Equal(2, runs.Count);
    }

    [Fact]
    public async Task ChecksOftenInFrontRarelyInTheBackgroundAndNeverWhenAway()
    {
        var (time, runs, scheduler) = Create();
        await time.AdvanceAsync(TimeSpan.FromMinutes(1.5));
        Assert.Equal(1, runs.Count);

        scheduler.SetActivity(SyncActivity.Background);
        await time.AdvanceAsync(TimeSpan.FromMinutes(5));
        Assert.Equal(1, runs.Count);
        await time.AdvanceAsync(TimeSpan.FromMinutes(6));
        Assert.Equal(2, runs.Count);

        scheduler.SetActivity(SyncActivity.Away);
        await time.AdvanceAsync(TimeSpan.FromHours(3));
        Assert.Equal(2, runs.Count);
    }

    [Fact]
    public async Task TheRateLimitPausesUntilGitHubSaysSo()
    {
        var (time, runs, scheduler) = Create();
        scheduler.PauseUntil(time.GetUtcNow() + TimeSpan.FromMinutes(30));
        await time.AdvanceAsync(TimeSpan.FromMinutes(10));
        Assert.Equal(0, runs.Count);
        await time.AdvanceAsync(TimeSpan.FromMinutes(20.5));
        Assert.Equal(1, runs.Count);
    }

    private static (ManualTime Time, Counter Runs, SyncScheduler Scheduler) Create()
    {
        var time = new ManualTime();
        var runs = new Counter();
        var scheduler = new SyncScheduler(_ => { runs.Count++; return Task.CompletedTask; }, time, SyncRhythm.Desktop);
        time.Settle = () => scheduler.Running;
        scheduler.SetActivity(SyncActivity.Active);
        return (time, runs, scheduler);
    }

    private sealed class Counter
    {
        public int Count { get; set; }
    }

    // A clock the test moves by hand, firing due timers on the way.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> timers = [];
        private DateTimeOffset now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

        // The run a timer or a call started: waited for rather than given a moment, which a busy computer overruns.
        public Func<Task> Settle { get; set; } = () => Task.CompletedTask;

        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state, now + dueTime);
            lock (timers)
            {
                timers.Add(timer);
            }

            return timer;
        }

        public async Task AdvanceAsync(TimeSpan by)
        {
            await Settle();
            var end = now + by;
            while (true)
            {
                Timer? next;
                lock (timers)
                {
                    next = timers.Where(t => t.Due <= end).OrderBy(t => t.Due).FirstOrDefault();
                    if (next is not null)
                    {
                        timers.Remove(next);
                    }
                }

                if (next is null)
                {
                    break;
                }

                if (next.Due > now)
                {
                    now = next.Due;
                }

                next.Fire();
                await Settle();
            }

            now = end;
        }

        private void Remove(Timer timer)
        {
            lock (timers)
            {
                timers.Remove(timer);
            }
        }

        private sealed class Timer : ITimer
        {
            private readonly ManualTime owner;
            private readonly TimerCallback callback;
            private readonly object? state;

            public Timer(ManualTime owner, TimerCallback callback, object? state, DateTimeOffset due)
            {
                this.owner = owner;
                this.callback = callback;
                this.state = state;
                Due = due;
            }

            public DateTimeOffset Due { get; }

            public void Fire() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

            public void Dispose() => owner.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
