using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using NUnit.Framework;
// LuaM-start
using System.Reflection;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;
using Robust.Client.GameStates;
using Robust.Server.GameStates;
using Robust.Shared.Timing;
// LuaM-end
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Robust.UnitTesting.Server.GameStates;

public sealed class PvsSystemTests : RobustIntegrationTest
{
    // LuaM-start
    /* LuaCorp - Count actual fixture copies across recipients and consecutive PVS passes.
       This code is licensed under AGPLv3. See AGPLv3.txt */
    [Test]
    public async Task FixtureSnapshotsExpireAfterEachSerializationPass()
    {
        var server = StartServer();
        await server.WaitIdleAsync();
        var players = await server.AddDummySessions(4);
        var pvs = server.System<PvsSystem>();
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.ThreadParallelCount, 1);
            server.CfgMan.SetCVar(CVars.NetPvsAsync, false);
            server.CfgMan.SetCVar(CVars.NetPVS, false);
            var em = server.EntMan;
            var map = server.System<SharedMapSystem>().CreateMap();
            var uid = em.SpawnEntity(null, new EntityCoordinates(map, Vector2.Zero));
            var body = em.AddComponent<PhysicsComponent>(uid);
            var shape = new PolygonShape();
            shape.SetAsBox(0.5f, 0.5f);
            server.System<FixtureSystem>().CreateFixture(uid, "box", new Fixture(shape, 0, 0, false), body: body);
            var comp = em.GetComponent<FixturesComponent>(uid);
            server.PvsTick(players);
            server.PvsTick(players);

            var field = typeof(PvsSystem).GetField("_getStateHandlers", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var handlers = (EntityEventBus.DirectedEventHandler?[]) field.GetValue(pvs)!;
            var netId = em.ComponentFactory.GetRegistration<FixturesComponent>().NetID!.Value;
            var original = handlers[netId]!;
            var copies = 0;
            handlers[netId] = (EntityUid entity, IComponent component, ref EntityEventBus.Unit args) =>
            {
                if (component == comp)
                    copies++;
                original(entity, component, ref args);
            };

            try
            {
                em.Dirty(uid, comp);
                server.PvsTick(players);
                Assert.That(copies, Is.EqualTo(1));

                shape = new PolygonShape();
                shape.SetAsBox(0.2f, 0.2f);
                server.System<FixtureSystem>().CreateFixture(uid, "other", new Fixture(shape, 0, 0, false), body: body);
                server.PvsTick(players);
                Assert.That(copies, Is.EqualTo(2));

                foreach (var player in players)
                    pvs.PlayerData[player].RequestedFull = true;
                server.PvsTick(players);
                Assert.That(copies, Is.EqualTo(2 + players.Length));
            }
            finally
            {
                handlers[netId] = original;
            }
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task MovingBodyMatchesClientSnapshotAcrossResync(bool asyncSend)
    {
        await using var pair = await StartConnectedPair();
        var (client, server) = pair;
        var state = client.ResolveDependency<IClientGameStateManager>();
        var timing = client.ResolveDependency<Robust.Client.Timing.IClientGameTiming>();
        await RunTicksSync(server, client, 10);
        var em = server.EntMan;
        NetEntity target = default;
        PhysicsComponent body = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            server.CfgMan.SetCVar(CVars.NetPvsAsync, asyncSend);
            var map = server.System<SharedMapSystem>().CreateMap();
            var player = em.SpawnEntity(null, new EntityCoordinates(map, Vector2.Zero));
            var session = server.PlayerMan.Sessions.Single();
            server.PlayerMan.SetAttachedEntity(session, player);
            server.PlayerMan.JoinGame(session);
            var uid = em.SpawnEntity(null, new EntityCoordinates(map, Vector2.One));
            target = em.GetNetEntity(uid);
            body = em.AddComponent<PhysicsComponent>(uid);
            var shape = new PolygonShape();
            shape.SetAsBox(0.5f, 0.5f);
            server.System<FixtureSystem>().CreateFixture(uid, "box", new Fixture(shape, 0, 0, false), body: body);
            var physics = server.System<SharedPhysicsSystem>();
            physics.SetBodyType(uid, BodyType.Dynamic, body: body);
            physics.SetLinearDamping(uid, body, 1f);
            physics.SetAngularDamping(uid, body, 1f);
            physics.SetLinearVelocity(uid, Vector2.UnitX, body: body);
            physics.SetAngularVelocity(uid, 1f, body: body);
        });

        var history = new Dictionary<GameTick, (Vector2 Linear, float Angular)>();
        for (var i = 0; i < 36; i++)
        {
            if (i == 16)
                await client.WaitPost(() => state.RequestFullState());
            var tick = server.Timing.CurTick;
            await RunTicksSync(server, client, 1);
            history[tick] = (body.LinearVelocity, body.AngularVelocity);
            if (i < 8 || i >= 16 && i < 26)
                continue;

            await client.WaitAssertion(() =>
            {
                var snapshot = state.GetFullRep()[target].Values.OfType<PhysicsComponentState>().Single();
                var expected = history[timing.LastRealTick];
                Assert.That(snapshot.LinearVelocity, Is.EqualTo(expected.Linear));
                Assert.That(snapshot.AngularVelocity, Is.EqualTo(expected.Angular));
            });
        }
        Assert.That(timing.LastRealTick, Is.GreaterThan(server.Timing.CurTick - 10));
    }

    // LuaM-end

    /// <summary>
    /// Checks that there are no issues when an entity changes PVS chunk location multiple times in a single tick.
    /// </summary>
    [Test]
    public async Task TestMultipleIndexChange()
    {
        await using var pair = await StartConnectedPair();
        var (client, server) = pair;

        var sEntMan = server.ResolveDependency<IEntityManager>();
        var confMan = server.ResolveDependency<IConfigurationManager>();
        var sPlayerMan = server.ResolveDependency<ISharedPlayerManager>();
        var xforms = sEntMan.System<SharedTransformSystem>();
        var maps = sEntMan.System<SharedMapSystem>();

        var cEntMan = client.ResolveDependency<IEntityManager>();
        var cPlayerMan = client.ResolveDependency<ISharedPlayerManager>();

        server.Post(() => confMan.SetCVar(CVars.NetPVS, true));

        await RunTicksSync(server, client, 10);

        // Set up map and grid
        EntityUid grid = default;
        EntityUid map = default;
        await server.WaitPost(() =>
        {
            map = server.System<SharedMapSystem>().CreateMap(out var mapId);
            var gridComp = maps.CreateGridEntity(mapId);
            maps.SetTile(gridComp, Vector2i.Zero, new Tile(1));
            grid = gridComp.Owner;
        });

        // Spawn player entity on grid 1
        EntityUid player = default;
        EntityUid other = default;
        TransformComponent otherXform = default!;
        var gridCoords = new EntityCoordinates(grid, new Vector2(0.5f, 0.5f));
        var mapCoords = new EntityCoordinates(map, new Vector2(2, 2));
        await server.WaitPost(() =>
        {
            player = sEntMan.SpawnAttachedTo(null, gridCoords);
            other = sEntMan.SpawnAttachedTo(null, gridCoords);
            otherXform = sEntMan.GetComponent<TransformComponent>(other);

            // Ensure map PVS chunk is not empty
            sEntMan.SpawnAttachedTo(null, mapCoords);

            // Attach player.
            var session = sPlayerMan.Sessions.First();
            server.PlayerMan.SetAttachedEntity(session, player);
            sPlayerMan.JoinGame(session);
        });

        await RunTicksSync(server, client, 10);

        // Check player got properly attached
        await client.WaitPost(() =>
        {
            var ent = cEntMan.GetNetEntity(cPlayerMan.LocalEntity);
            Assert.That(ent, Is.EqualTo(sEntMan.GetNetEntity(player)));
        });

        // Move the player off-grid and back onto the grid in the same tick
        xforms.SetCoordinates(other, otherXform, mapCoords);
        xforms.SetCoordinates(other, otherXform, gridCoords);

        // Run for a few ticks. The test just checks that no PVS asserts/errors happen.
        await RunTicksSync(server, client, 10);

        // Repeat but in the opposite direction ( map -> grid -> map )
        // first move to map and wait a bit.
        xforms.SetCoordinates(other, otherXform, mapCoords);
        await RunTicksSync(server, client, 10);

        // Move to and off grid in the same tick
        xforms.SetCoordinates(other, otherXform, gridCoords);
        xforms.SetCoordinates(other, otherXform, mapCoords);

        // wait for errors.
        await RunTicksSync(server, client, 10);

    }
}

