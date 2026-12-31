using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using Prometheus;
using Robust.Shared.Analyzers;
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

    [Virtual]
    private class RecordingBulkJob(int amount, int batchSize) : IParallelBulkRobustJob
    {
        public readonly int[] Runs = new int[amount];
        public readonly ConcurrentQueue<(int Start, int End)> Ranges = new();
        // Each thread appends only to its own list, recording exact per-participant execution order.
        public readonly ConcurrentDictionary<int, List<int>> ThreadBatches = new();
        public int BatchSize => batchSize;

        public void ExecuteRange(int startIndex, int endIndex)
        {
            Ranges.Enqueue((startIndex, endIndex));
            ThreadBatches.GetOrAdd(Environment.CurrentManagedThreadId, _ => new List<int>())
                .Add(startIndex / batchSize);
            for (var index = startIndex; index < endIndex; index++)
                Interlocked.Increment(ref Runs[index]);
        }
    }

    private static Counter.Child GetAdaptiveClaimsCounter(string jobName)
    {
        var field = typeof(ParallelManager).GetField("AdaptiveClaimsCounter", BindingFlags.NonPublic | BindingFlags.Static)!;
        return ((Lazy<Counter>) field.GetValue(null)!).Value.WithLabels(jobName);
    }

    // Separate type name isolates the existing production metric label from all other job tests.
    private sealed class ClaimMetricBulkJob(int amount, int batchSize) : RecordingBulkJob(amount, batchSize);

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
        var claims = GetAdaptiveClaimsCounter(nameof(RecordingBulkJob));
        var claimsBefore = claims.Value;

        parallel.ProcessNow(job, amount);

        var expectedStride = offset < 0 ? 1 : 2;
        var expectedClaims = (double) (((long) batches + expectedStride - 1) / expectedStride);
        var expectedRanges = Enumerable.Range(0, batches)
            .Select(i => (Start: i * batchSize, End: Math.Min((i + 1) * batchSize, amount)));
        Assert.Multiple(() =>
        {
            Assert.That(job.Runs, Is.All.EqualTo(1));
            Assert.That(job.Ranges.ToArray(), Is.EquivalentTo(expectedRanges),
                "Claiming multiple batches must not merge or alter the original ExecuteRange boundaries.");
            Assert.That(claims.Value - claimsBefore, Is.EqualTo(expectedClaims),
                $"Expected {expectedClaims} claims for {batches} batches at stride {expectedStride}.");
            if (offset >= 0)
            {
                // The stride is two here: each complete claim must execute (2k, 2k+1) consecutively on one participant.
                foreach (var sequence in job.ThreadBatches.Values)
                {
                    for (var idx = 0; idx < sequence.Count; idx++)
                    {
                        var batch = sequence[idx];
                        if (batch % 2 == 0 && batch + 1 < batches)
                        {
                            Assert.That(idx + 1, Is.LessThan(sequence.Count),
                                $"Batch {batch} must be immediately followed by {batch + 1} on the same participant.");
                            Assert.That(sequence[idx + 1], Is.EqualTo(batch + 1),
                                $"Batch {batch} and {batch + 1} belong to the same two-batch claim.");
                            idx++;
                        }
                    }
                }
            }
        });
    }

    [Test]
    public void AdaptiveProcessNowPublishesSelectedClaimGroups()
    {
        // 65 original batches at budget 2: stride 2, hence 33 claim groups including the final single batch.
        const int batchSize = 7;
        const int batches = 65;
        const int amount = batches * batchSize - 3;
        // Inspect the actual scheduler's counter, not a second counter registered by the test. Its value
        // measures selected claim groups, while AdaptiveRangeCoverage checks the actual job callbacks.
        var claims = GetAdaptiveClaimsCounter(nameof(ClaimMetricBulkJob));
        var before = claims.Value;

        var legacy = new ParallelManager();
        var legacyJob = new ClaimMetricBulkJob(amount, batchSize);
        legacy.ProcessNow(legacyJob, amount);
        Assert.That(claims.Value, Is.EqualTo(before), "Legacy mode does not publish adaptive claim groups.");

        var adaptive = new ParallelManager();
        adaptive.EnableAdaptiveServerMode(2);
        var adaptiveJob = new ClaimMetricBulkJob(amount, batchSize);
        adaptive.ProcessNow(adaptiveJob, amount);
        Assert.Multiple(() =>
        {
            Assert.That(claims.Value - before, Is.EqualTo(33d), "Adaptive mode selected two original batches per claim.");
            Assert.That(legacyJob.Runs, Is.All.EqualTo(1));
            Assert.That(adaptiveJob.Runs, Is.All.EqualTo(1));
            Assert.That(legacyJob.Ranges.ToArray(), Is.EquivalentTo(adaptiveJob.Ranges.ToArray()));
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
            Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref started) > 0, TimeSpan.FromSeconds(5)), Is.True,
                "At least one queued blocker must start before exercising the busy pool.");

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
