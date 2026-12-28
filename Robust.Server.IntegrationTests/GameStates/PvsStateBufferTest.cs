using System.Reflection;
using Moq;
using NUnit.Framework;
using Robust.Server.GameStates;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using Is = NUnit.Framework.Is;

namespace Robust.Server.IntegrationTests.GameStates;

internal sealed class PvsStateBufferTest : RobustIntegrationTest
{
    [Test]
    public void FailedSerializationDoesNotPublishPartialOrStaleSnapshot()
    {
        using var memory = new ResizableMemoryRegion<PvsData>(64);
        var data = new PvsSession(Mock.Of<ICommonSession>(), memory, 8);
        var serializer = new Mock<IRobustSerializer>();
        var state = new GameState(GameTick.Zero, new GameTick(1), 0,
            data.States, data.PlayerStates, data.Deletions);

        serializer.Setup(s => s.SerializeDirect(It.IsAny<Stream>(), state))
            .Callback<Stream, GameState>((stream, _) => stream.WriteByte(1));
        data.SerializeStateBuffer(serializer.Object, state);
        var reusable = data.StateStream!;
        Assert.That(reusable.ToArray(), Is.EqualTo(new byte[] { 1 }));

        serializer.Setup(s => s.SerializeDirect(It.IsAny<Stream>(), state))
            .Callback<Stream, GameState>((stream, _) =>
            {
                stream.WriteByte(2);
                stream.WriteByte(3);
                throw new InvalidOperationException("Injected serialization failure");
            });
        Assert.Throws<InvalidOperationException>(() => data.SerializeStateBuffer(serializer.Object, state));
        Assert.That(data.StateStream, Is.Null);

        serializer.Setup(s => s.SerializeDirect(It.IsAny<Stream>(), state))
            .Callback<Stream, GameState>((stream, _) => stream.WriteByte(4));
        data.SerializeStateBuffer(serializer.Object, state);
        Assert.That(data.StateStream, Is.SameAs(reusable));
        Assert.That(data.StateStream!.ToArray(), Is.EqualTo(new byte[] { 4 }));
    }

    [Test]
    public async Task MissingSnapshotDoesNotAcknowledgeARealSession()
    {
        var server = StartServer();
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            using var memory = new ResizableMemoryRegion<PvsData>(64);
            using var context = new ZStdCompressionContext();
            var channel = new Mock<INetChannel>();
            channel.SetupGet(c => c.IsConnected).Returns(true);
            var session = new Mock<ICommonSession>();
            session.SetupGet(s => s.Channel).Returns(channel.Object);
            var data = new PvsSession(session.Object, memory, 8)
            {
                LastReceivedAck = new GameTick(7),
                RequestedFull = true,
                ForceSendReliably = true,
            };
            var pvs = server.System<PvsSystem>();
            var send = typeof(PvsSystem).GetMethod("SendSessionState", BindingFlags.Instance | BindingFlags.NonPublic)!;
            send.Invoke(pvs, new object[] { data, context, new GameTick(8) });
            Assert.That(data.LastReceivedAck, Is.EqualTo(new GameTick(7)));
            Assert.That(data.RequestedFull, Is.True);
            Assert.That(pvs.PendingAcks, Does.Not.Contain(session.Object));
        });
    }
}
