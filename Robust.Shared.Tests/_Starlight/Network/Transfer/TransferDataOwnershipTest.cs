using Lidgren.Network;
using NUnit.Framework;
using Robust.Shared.Network.Messages.Transfer;

namespace Robust.Shared.Tests.Network.Transfer;

[TestFixture]
internal sealed class TransferDataOwnershipTest
{
    [TestCase(0)]
    [TestCase(13)]
    [TestCase(16384)]
    public void ReceivePayloadHasIndependentExactSizeStorage(int length)
    {
        var payload = Enumerable.Range(0, length).Select(i => (byte)i).ToArray();
        // Instantiate the buffers directly: a NetPeer would probe host networking even without starting it.
        var packet = (NetOutgoingMessage)Activator.CreateInstance(typeof(NetOutgoingMessage), nonPublic: true)!;
        packet.Data = new byte[length + 16];
        new MsgTransferData { Data = new ArraySegment<byte>(payload) }.WriteToBuffer(packet, null!);
        var incoming = (NetIncomingMessage)Activator.CreateInstance(typeof(NetIncomingMessage), nonPublic: true)!;
        incoming.Data = packet.Data;
        incoming.LengthBits = packet.LengthBits;

        var decoded = new MsgTransferData();
        decoded.ReadFromBuffer(incoming, null!);

        Assert.That(decoded.Data.Array!.Length, Is.EqualTo(length));
        Assert.That(decoded.Data.AsSpan().ToArray(), Is.EqualTo(payload));
        Assert.That(decoded.Data.Array, Is.Not.SameAs(packet.Data));
    }
}
