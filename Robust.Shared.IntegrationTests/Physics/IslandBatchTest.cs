using System.Diagnostics;
using System.Numerics;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Threading;

namespace Robust.UnitTesting.Shared.Physics;

[TestFixture, NonParallelizable]
internal sealed class IslandBatchTest : RobustIntegrationTest
{
    [Test]
    public void PartitionEdges()
    {
        uint[] weights = [12, 12, 1, uint.MaxValue, 0, 23];
        var ends = new uint[weights.Length];
        Assert.That(SharedPhysicsSystem.PlanManaged(weights, ends), Is.EqualTo(4));
        Assert.That(ends[..4], Is.EqualTo(new uint[] { 2, 3, 4, 6 }));
        Assert.That(SharedPhysicsSystem.PlanNative(weights, weights, 6), Is.Zero);
        Assert.That(SharedPhysicsSystem.PlanNative(weights, ends, 7), Is.Zero);
    }

    [Test]
    public void NativeParity()
    {
        if (Environment.GetEnvironmentVariable("RUSTSPACE_TEST_NATIVE") != "1")
            Assert.Ignore("Build rustspace_islands and enable RUSTSPACE_TEST_NATIVE.");

        var rng = new Random(4217);
        var weights = new uint[1024];
        var expected = new uint[1024];
        var actual = new uint[1024];
        for (var n = 1; n <= weights.Length; n++)
        {
            for (var i = 0; i < n; i++)
                weights[i] = (uint) rng.Next(32);

            var count = SharedPhysicsSystem.PlanManaged(weights.AsSpan(0, n), expected);
            Assert.That(SharedPhysicsSystem.PlanNative(weights, actual, n), Is.EqualTo(count));
            Assert.That(actual.AsSpan(0, count).SequenceEqual(expected.AsSpan(0, count)), Is.True);
        }
    }

    [Test]
    public async Task WeldedPairs()
    {
        var bench = Environment.GetEnvironmentVariable("RUSTSPACE_BENCH") == "1";
        ThreadPool.GetMaxThreads(out var maxWorkers, out var maxIo);
        try
        {
            await CompareScenes(bench);
        }
        finally
        {
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
        }
    }

    private async Task CompareScenes(bool bench)
    {
        var native = Environment.GetEnvironmentVariable("RUSTSPACE_TEST_NATIVE") == "1";
        var modes = new[] { "off", "managed", "rust" };
        var baseline = new List<(Vector2, double, Vector2, float)>();
        for (var round = bench ? -1 : 0; round < (bench ? 6 : 1); round++)
        {
            foreach (var mode in modes)
            {
                var state = await RunScene(mode, round, bench, native);
                if (baseline.Count == 0)
                    baseline = state;
                else
                    Assert.That(state, Is.EqualTo(baseline), mode);
            }

            Array.Reverse(modes);
        }
    }

    private async Task<List<(Vector2, double, Vector2, float)>> RunScene(string mode, int round, bool bench, bool native)
    {
        var state = new List<(Vector2, double, Vector2, float)>();
        var options = new ServerIntegrationOptions { Pool = false };
        options.CVarOverrides["thread.parallel_count"] = Environment.GetEnvironmentVariable("RUSTSPACE_TEST_WORKERS") ?? "8";
        var server = StartServer(options);
        await server.WaitIdleAsync();
        var ent = server.ResolveDependency<IEntityManager>();
        var workers = server.ResolveDependency<IParallelManager>().ParallelProcessCount;
        await server.WaitPost(() =>
        {
            var physics = ent.System<SharedPhysicsSystem>();
            var fixtures = ent.System<FixtureSystem>();
            var joints = ent.System<SharedJointSystem>();
            var maps = ent.System<SharedMapSystem>();
            var pairs = bench ? 512 : 160;
            var map = maps.CreateMap(out var id);
            var bodies = new List<(TransformComponent Transform, PhysicsComponent Body)>();

            EntityUid Spawn(Vector2 position)
            {
                var uid = ent.SpawnAttachedTo(null, new EntityCoordinates(map, position));
                var body = ent.AddComponent<PhysicsComponent>(uid);
                physics.SetBodyType(uid, BodyType.Dynamic, body: body);
                physics.SetSleepingAllowed(uid, body, false);
                fixtures.CreateFixture(uid, "fix", new Fixture(new PhysShapeCircle(0.4f), 1, 1, true), body: body);
                physics.SetCanCollide(uid, true, body: body);
                physics.WakeBody(uid, body: body);
                bodies.Add((ent.GetComponent<TransformComponent>(uid), body));
                return uid;
            }

            for (var i = 0; i < pairs; i++)
            {
                var a = Spawn(new Vector2(5 * i, 0));
                var b = Spawn(new Vector2(5 * i + 2, 0));
                joints.GetOrCreateWeldJoint(a, b, "pair");
                physics.SetLinearVelocity(a, new Vector2(0, 1));
            }

            const float dt = 1f / 30;
            for (var i = 0; i < 10; i++)
                physics.Update(dt);

            physics.IslandBatchMode = mode;
            for (var i = 0; i < 10; i++)
                physics.Update(dt);

            var steps = bench ? 100 : 4;
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < steps; i++)
                physics.Update(dt);

            var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds / steps;
            TestContext.Progress.WriteLine(FormattableString.Invariant(
                $"island,{workers},{Environment.ProcessorCount},{round},{mode},{physics.LastIslandBatches},{ms:F6}"));
            if (mode == "off")
                Assert.That(physics.LastIslandBatches, Is.Zero);
            if ((mode == "managed" || mode == "rust" && native) && workers is > 1 and <= 16)
                Assert.That(physics.LastIslandBatches, Is.GreaterThan(0));
            foreach (var (transform, body) in bodies)
                state.Add((transform.LocalPosition, transform.LocalRotation.Theta, body.LinearVelocity, body.AngularVelocity));

            maps.DeleteMap(id);
        });
        server.Stop();
        return state;
    }
}
