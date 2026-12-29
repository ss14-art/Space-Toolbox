using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Robust.Shared.Threading;

namespace Robust.Shared.IntegrationTests.Threading;

/// <summary>
/// Lupine: a blocking parallel job's caller claims batches too. Its batches used to queue behind whatever already
/// filled the thread pool, such as the async PVS send of the last tick, while the game thread slept.
/// </summary>
[TestFixture, NonParallelizable, TestOf(typeof(ParallelManager))]
internal sealed class ParallelCallerRuns_Test
{
    private sealed class CountingJob(int amount, int batchSize, Action? beforeExecute = null) : IParallelRobustJob
    {
        public readonly int[] Runs = new int[amount];
        public readonly int[] Threads = new int[amount];
        public int BatchSize => batchSize;

        public void Execute(int index)
        {
            beforeExecute?.Invoke();
            Interlocked.Increment(ref Runs[index]);
            Threads[index] = Environment.CurrentManagedThreadId;
        }
    }

    private sealed class RecordingBulkJob(int amount, int batchSize) : IParallelBulkRobustJob
    {
        public readonly int[] Runs = new int[amount];
        public readonly ConcurrentQueue<(int Start, int End)> Ranges = new();
        public int BatchSize => batchSize;

        public void ExecuteRange(int startIndex, int endIndex)
        {
            Ranges.Enqueue((startIndex, endIndex));
            for (var index = startIndex; index < endIndex; index++)
                Interlocked.Increment(ref Runs[index]);
        }
    }

    [Test]
    public void EveryIndexRunsOnce([Values(3, 64, 1000, 4097)] int amount, [Values(1, 7, 64)] int batchSize)
    {
        var parallel = new ParallelManager();
        var job = new CountingJob(amount, batchSize);

        parallel.ProcessNow(job, amount);

        Assert.That(job.Runs, Is.All.EqualTo(1));
    }

    [Test]
    public void AdaptiveBudget([Values(1, 2, 4, 6, 8, 10, 12, 14, 16)] int cpus)
    {
        Assert.That(ServerParallelPolicy.Budget(0, cpus), Is.EqualTo(cpus));
        Assert.That(ServerParallelPolicy.Budget(1000, cpus), Is.EqualTo(cpus));
        Assert.That(ServerParallelPolicy.Budget(1, cpus), Is.EqualTo(1));
        Assert.That(ServerParallelPolicy.Helpers(1000, cpus), Is.EqualTo(cpus - 1));
        Assert.That(ServerParallelPolicy.Helpers(1, cpus), Is.Zero);
        Assert.That(ServerParallelPolicy.ClaimSize(1, cpus), Is.EqualTo(1));
    }

    [Test]
    public void AdaptiveExactCoverage([Values(1, 2, 4)] int cpus, [Values(1, 7, 64)] int batchSize)
    {
        var parallel = new ParallelManager();
        parallel.EnableAdaptiveServerMode(cpus);
        for (var repeat = 0; repeat < 3; repeat++)
        {
            var job = new CountingJob(4097, batchSize);
            parallel.ProcessNow(job, job.Runs.Length);
            Assert.That(job.Runs, Is.All.EqualTo(1));
        }
    }

    [Test]
    public void AdaptiveClaimSizeBoundaries([Values(2, 4, 6, 8, 9, 10, 12, 14, 16, 65)] int cpus)
    {
        var target = cpus * 16;
        // Just above the target must not cut the number of available claims in half.
        Assert.That(ServerParallelPolicy.ClaimSize(target - 1, cpus), Is.EqualTo(1));
        Assert.That(ServerParallelPolicy.ClaimSize(target, cpus), Is.EqualTo(1));
        Assert.That(ServerParallelPolicy.ClaimSize(target + 1, cpus), Is.EqualTo(1));
        Assert.That(ServerParallelPolicy.ClaimSize(2 * target - 1, cpus), Is.EqualTo(1));
        Assert.That(ServerParallelPolicy.ClaimSize(2 * target, cpus), Is.EqualTo(2));
        Assert.That(ServerParallelPolicy.ClaimSize(3 * target - 1, cpus), Is.EqualTo(2));
        Assert.That(ServerParallelPolicy.ClaimSize(3 * target, cpus), Is.EqualTo(3));
        Assert.That(ServerParallelPolicy.ClaimSize(16 * target - 1, cpus), Is.EqualTo(15));
        Assert.That(ServerParallelPolicy.ClaimSize(16 * target, cpus), Is.EqualTo(16));
        Assert.That(ServerParallelPolicy.ClaimSize(int.MaxValue, cpus), Is.EqualTo(16));
    }

    [TestCase(1, 1)]
    [TestCase(145, 145)]
    [TestCase(int.MaxValue, int.MaxValue)]
    public void AdaptiveSingleParticipantClaimSize(int batches, int expected)
    {
        Assert.That(ServerParallelPolicy.ClaimSize(batches, 1), Is.EqualTo(expected));
    }

    [Test]
    public void AdaptiveClaimGroupCount()
    {
        for (var cpus = 1; cpus <= 16; cpus++)
        for (var batches = 2; batches < 5000; batches += 17)
        {
            var stride = ServerParallelPolicy.ClaimSize(batches, cpus);
            Assert.That(stride, Is.InRange(1, batches));
            var groups = ((long) batches + stride - 1) / stride;
            if (cpus > 1)
                Assert.That(groups, Is.GreaterThanOrEqualTo(Math.Min(batches, cpus * 16)));
        }
    }

    [Test]
    public void AdaptiveRangeCoverage(
        [Values(2, 6, 16)] int cpus,
        [Values(-1, 0, 1)] int offset,
        [Values(0, 3)] int tail)
    {
        const int batchSize = 7;
        // The stride changes from one to two at 32 batches per participant. Also exercise a short final batch.
        var batches = 2 * 16 * cpus + offset;
        var amount = batches * batchSize - tail;
        var parallel = new ParallelManager();
        parallel.EnableAdaptiveServerMode(cpus);
        var job = new RecordingBulkJob(amount, batchSize);

        parallel.ProcessNow(job, amount);

        var expectedRanges = Enumerable.Range(0, batches)
            .Select(i => (Start: i * batchSize, End: Math.Min((i + 1) * batchSize, amount)));
        Assert.Multiple(() =>
        {
            Assert.That(job.Runs, Is.All.EqualTo(1));
            Assert.That(job.Ranges.ToArray(), Is.EquivalentTo(expectedRanges),
                "Claiming multiple batches must not merge or alter the original ExecuteRange boundaries.");
        });
    }

    [Test]
    public void FinishesWhileThePoolIsBusy([Values(false, true)] bool adaptive)
    {
        var parallel = new ParallelManager();
        if (adaptive)
            parallel.EnableAdaptiveServerMode(Environment.ProcessorCount);
        // Not disposed: queued blockers may still run after the test has released them.
        var release = new ManualResetEventSlim();
        var callerEntered = new ManualResetEventSlim();
        var blockers = Environment.ProcessorCount * 4;
        var started = 0;
        var watchdogReleased = false;

        for (var i = 0; i < blockers; i++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                Interlocked.Increment(ref started);
                release.Wait(TimeSpan.FromSeconds(30));
            }, null);
        }

        // A plain thread releases BOTH gates on timeout so a failure cannot leave workers waiting.
        // Waiting on release also lets the watchdog exit immediately on the normal path.
        var watchdog = new Thread(() =>
        {
            if (release.Wait(TimeSpan.FromSeconds(10)))
                return;

            Volatile.Write(ref watchdogReleased, true);
            callerEntered.Set();
            release.Set();
        }) { IsBackground = true };
        watchdog.Start();

        try
        {
            SpinWait.SpinUntil(() => Volatile.Read(ref started) >= Environment.ProcessorCount, TimeSpan.FromSeconds(5));

            const int amount = 256;
            var caller = Environment.CurrentManagedThreadId;
            // A worker can claim at most one group before blocking on its first index. Both scheduling
            // policies leave more claim groups than helpers, so at least one group remains for the caller.
            // Unlike racing the original fast CountingJob, this guarantees caller participation until timeout.
            var job = new CountingJob(amount, 4, () =>
            {
                if (Environment.CurrentManagedThreadId == caller)
                    callerEntered.Set();
                else
                    callerEntered.Wait();
            });
            var watch = Stopwatch.StartNew();
            parallel.ProcessNow(job, amount);
            watch.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(job.Runs, Is.All.EqualTo(1));
                Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)),
                    "the caller waited for a busy pool instead of running its batches");
                Assert.That(Volatile.Read(ref watchdogReleased), Is.False, "the watchdog had to release the caller gate");
                Assert.That(job.Threads, Has.Some.EqualTo(caller), "the caller did not run its available group");
            });
        }
        finally
        {
            callerEntered.Set();
            release.Set();
            watchdog.Join();
        }
    }
}
