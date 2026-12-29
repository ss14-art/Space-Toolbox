using System;

namespace Robust.Shared.Threading;

/// <summary>Bounded server-only scheduling policy for the opt-in experiment.</summary>
internal static class ServerParallelPolicy
{
    // Avoid provisioning an unbounded number of persistent helpers on huge hosts.
    internal static int NormalizeProcessorCount(int processorCount) => Math.Clamp(processorCount, 1, 65);

    // Budget includes the calling simulation thread. 0 means auto from the actual process CPU allocation.
    internal static int Budget(int configured, int cpuCount) => Math.Clamp(
        configured <= 0 ? NormalizeProcessorCount(cpuCount) : configured, 1, NormalizeProcessorCount(cpuCount));

    internal static int Helpers(int batchCount, int budget) => Math.Max(0, Math.Min(batchCount - 1, budget - 1));

    // Keep at least roughly 16 claims per participant when there is enough work; leave small/heterogeneous
    // physics jobs with their original fine granularity. Coalesce only very high-fanout blocking jobs.
    internal static int ClaimSize(int batches, int participants)
    {
        if (batches <= 1)
            return 1;
        if (participants <= 1)
            return batches;
        var target = (long) participants * 16;
        // Floor the stride so a partial extra group cannot halve the number of available claims.
        return (int) Math.Clamp((long) batches / target, 1, 16);
    }
}
