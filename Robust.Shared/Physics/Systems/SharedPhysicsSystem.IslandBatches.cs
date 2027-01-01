using System;
using System.Runtime.InteropServices;
using Robust.Shared.Threading;

namespace Robust.Shared.Physics.Systems;

public abstract partial class SharedPhysicsSystem
{
    internal string? IslandBatchMode = Environment.GetEnvironmentVariable("RUSTSPACE_ISLANDS");
    private IslandBatchJob? _batchJob;
    internal int LastIslandBatches { get; private set; }

    private bool TryBatchIslands(Span<IslandData> islands, bool prediction)
    {
        LastIslandBatches = 0;
        if (IslandBatchMode is not ("managed" or "rust") || prediction || !_netMan.IsServer)
            return false;

        if (islands.Length < 64 || _parallel.ParallelProcessCount < 2)
            return false;

        var job = _batchJob ??= new IslandBatchJob(_solveIslandsJob);
        var count = job.Prepare(islands, IslandBatchMode == "rust");
        if (count < 2 || count < Math.Min(Environment.ProcessorCount, _parallel.ParallelProcessCount) || count >= islands.Length)
            return false;

        LastIslandBatches = count;
        _parallel.ProcessNow(job, count);
        return true;
    }

    private sealed class IslandBatchJob(SolveIslandsJob solver) : IParallelRobustJob
    {
        private uint[] _weights = [];
        private uint[] _ends = [];
        private bool _unavailable;
        public int MinimumBatchParallel => 1;

        public int Prepare(Span<IslandData> islands, bool native)
        {
            if (native && _unavailable)
                return 0;

            if (_weights.Length < islands.Length)
            {
                var size = Math.Max(islands.Length, _weights.Length * 2);
                _weights = new uint[size];
                _ends = new uint[size];
            }

            for (var i = 0; i < islands.Length; i++)
            {
                ref readonly var island = ref islands[i];
                _weights[i] = (uint) Math.Max(1, island.Bodies.Count + island.Contacts.Count + island.Joints.Count);
            }

            if (!native)
                return PlanManaged(_weights.AsSpan(0, islands.Length), _ends);

            try
            {
                return PlanNative(_weights, _ends, islands.Length);
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                _unavailable = true;
                return 0;
            }
        }

        public void Execute(int index)
        {
            var start = index == 0 ? 0 : (int) _ends[index - 1];
            var end = (int) _ends[index];
            Exception? failure = null;
            for (var i = start; i < end; i++)
            {
                try
                {
                    solver.Execute(i);
                }
                catch (Exception e)
                {
                    // A failed solve must not skip the other islands in this claim.
                    failure = failure == null ? e : new AggregateException(failure, e);
                }
            }

            if (failure != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
    }

    internal static int PlanManaged(ReadOnlySpan<uint> weights, Span<uint> ends)
    {
        var count = 0;
        ulong sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            var cost = Math.Max(1u, weights[i]);
            if (sum != 0 && sum + cost > 24)
            {
                ends[count++] = (uint) i;
                sum = 0;
            }

            sum += cost;
        }

        if (sum != 0)
            ends[count++] = (uint) weights.Length;
        return count;
    }

    [DllImport("rustspace_islands", EntryPoint = "rustspace_plan_v1", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.SafeDirectories)]
    private static extern unsafe uint Plan(uint* weights, uint* ends, uint length);

    internal static unsafe int PlanNative(uint[] weights, uint[] ends, int length)
    {
        if (weights == ends || length <= 0 || length > weights.Length || length > ends.Length)
            return 0;

        uint count;
        fixed (uint* input = weights, output = ends)
            count = Plan(input, output, (uint) length);

        // Only accept a disjoint, complete partition of the original index range.
        if (count == 0 || count > length || ends[count - 1] != length)
            return 0;

        uint previous = 0;
        for (var i = 0; i < count; i++)
        {
            if (ends[i] <= previous)
                return 0;
            previous = ends[i];
        }

        return (int) count;
    }
}
