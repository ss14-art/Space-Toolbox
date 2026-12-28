using System.Reflection;
using Moq;
using NUnit.Framework;
using Prometheus;
using Robust.Server.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using Is = NUnit.Framework.Is;

namespace Robust.Server.IntegrationTests.GameObjects;

// The gauge belongs to the default process-wide Prometheus registry.
[NonParallelizable]
internal sealed class EntityMsgQueueMetricTest : RobustIntegrationTest
{
    [Test]
    public async Task GaugeTracksMessagesRemainingAfterTick()
    {
        var server = StartServer();
        await server.WaitIdleAsync();

        var gauge = (Gauge) typeof(ServerEntityManager)
            .GetField("EntityMsgQueueSize", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        await server.WaitAssertion(() =>
        {
            var queue = (PriorityQueue<(ulong, MsgEntity)>) typeof(ServerEntityManager)
                .GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.EntMan)!;
            var channel = Mock.Of<INetChannel>(); // A disconnected session is discarded when its message is due.
            var now = server.Timing.CurTick;
            queue.Add((1, new MsgEntity { MsgChannel = channel, SourceTick = now }));
            queue.Add((2, new MsgEntity { MsgChannel = channel, SourceTick = new GameTick(now.Value + 2) }));
            queue.Add((3, new MsgEntity { MsgChannel = channel, SourceTick = new GameTick(now.Value + 2) }));
        });

        await server.WaitRunTicks(1);
        Assert.That(gauge.Value, Is.EqualTo(2));

        await server.WaitRunTicks(2);
        Assert.That(gauge.Value, Is.Zero);
    }
}
