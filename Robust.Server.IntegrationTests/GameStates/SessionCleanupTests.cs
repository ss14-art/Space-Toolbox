using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using Robust.Server.GameStates;
using Robust.Server.Physics;
using Robust.Shared;
using Robust.Shared.Player;

namespace Robust.UnitTesting.Server.GameStates;

public sealed class SessionCleanupTests : RobustIntegrationTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task PvsReleasesDisconnectedSessions(bool asyncSend)
    {
        var server = StartServer();
        await server.WaitIdleAsync();
        var players = await server.AddDummySessions(2);
        var pvs = server.System<PvsSystem>();
        var seen = (HashSet<ICommonSession>) typeof(PvsSystem)
            .GetField("_seenAllEnts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pvs)!;
        var disconnected = (List<ICommonSession>) typeof(PvsSystem)
            .GetField("_disconnected", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pvs)!;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.NetPVS, false);
            server.CfgMan.SetCVar(CVars.NetPvsAsync, asyncSend);
            server.PvsTick(players);
            Assert.That(seen, Does.Contain(players[0]));
            Assert.That(seen, Does.Contain(players[1]));
            Assert.That(pvs.PlayerData.ContainsKey(players[0]), Is.True);
        });

        await server.RemoveDummySession(players[0]);
        await server.WaitAssertion(() =>
        {
            Assert.That(disconnected, Does.Contain(players[0]));
            pvs.ProcessDisconnections();
            Assert.That(disconnected, Is.Empty);
            Assert.That(seen, Does.Not.Contain(players[0]));
            Assert.That(pvs.PlayerData.ContainsKey(players[0]), Is.False);
            Assert.That(seen, Does.Contain(players[1]));
            Assert.That(pvs.PlayerData.ContainsKey(players[1]), Is.True);

            // Processing again must not retain or repeatedly visit the same session.
            pvs.ProcessDisconnections();
            Assert.That(disconnected, Is.Empty);
        });
    }

    [Test]
    public async Task GridDebugSubscriptionsAreReleasedOnDisconnect()
    {
        var server = StartServer();
        await server.WaitIdleAsync();
        var players = await server.AddDummySessions(2);
        var gridFixtures = server.System<GridFixtureSystem>();
        await server.WaitAssertion(() =>
        {
            gridFixtures.AddDebugSubscriber(players[0]);
            gridFixtures.AddDebugSubscriber(players[1]);
            Assert.That(gridFixtures.IsSubscribed(players[0]), Is.True);
            Assert.That(gridFixtures.IsSubscribed(players[1]), Is.True);
        });

        await server.RemoveDummySession(players[0]);
        await server.WaitAssertion(() =>
        {
            Assert.That(gridFixtures.IsSubscribed(players[0]), Is.False);
            Assert.That(gridFixtures.IsSubscribed(players[1]), Is.True);
        });
        await server.RemoveDummySession(players[1]);
        await server.WaitAssertion(() => Assert.That(gridFixtures.IsSubscribed(players[1]), Is.False));
    }
}
