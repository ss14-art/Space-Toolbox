using Lidgren.Network;
using NUnit.Framework;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Utility;

namespace Robust.Shared.Tests.Networking;

[TestFixture]
public sealed class MsgStateDeliveryTests
{
    [TestCase(64)]
    [TestCase(2048)]
    public void ReliabilityUsesActualEncodedSize(int length)
    {
        var bytes = new byte[length];
        new System.Random(42).NextBytes(bytes);
        using var stream = new MemoryStream();
        stream.Write(bytes);
        using var context = new ZStdCompressionContext();
        using var payload = ZStdPayload.Create(stream, context, MsgState.CompressionThreshold);
        Assert.That(payload.IsCompressed, Is.EqualTo(length > MsgState.CompressionThreshold));
        var msg = new MsgState { Payload = payload, ReliableSize = 1 };
        // Creating a NetPeer probes the host network even without starting it.
        // Construct only the same packet buffer used by NetPeer.CreateMessage.
        var packet = (NetOutgoingMessage) Activator.CreateInstance(typeof(NetOutgoingMessage), nonPublic: true)!;
        packet.Data = new byte[msg.EstimateBufferSize()];
        packet.Write((byte) 0); // Match NetManager's one-byte message identifier.
        Assert.That(msg.ShouldSendReliably(), Is.False);
        msg.WriteToBuffer(packet, null!); // The serialized payload needs no serializer at this stage.
        Assert.That(msg.MsgSize, Is.EqualTo(packet.LengthBytes));
        Assert.That(msg.EstimateBufferSize(), Is.EqualTo(packet.LengthBytes));
        Assert.That(msg.DeliveryMethod, Is.EqualTo(NetDeliveryMethod.ReliableUnordered));
        msg.ReliableSize = msg.MsgSize;
        Assert.That(msg.DeliveryMethod, Is.EqualTo(NetDeliveryMethod.Unreliable));
        msg.ReliableSize = 0;
        Assert.That(msg.DeliveryMethod, Is.EqualTo(NetDeliveryMethod.Unreliable));
        msg.ForceSendReliably = true;
        Assert.That(msg.DeliveryMethod, Is.EqualTo(NetDeliveryMethod.ReliableUnordered));
    }
}
