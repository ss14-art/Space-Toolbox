using System.Reflection;
using Moq;
using NUnit.Framework;
using Robust.Client.Replays.Loading;
using Robust.Shared.Utility;

namespace Robust.Client.Tests.Replays;

[TestFixture]
internal sealed class ReplayLoadErrorTest
{
    [Test]
    public void InvalidZipDisposesStream()
    {
        var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        Assert.That(() => ReplayFileReaderZip.OpenArchive(stream, new ResPath("replay")),
            Throws.InstanceOf<InvalidDataException>());
        Assert.That(stream.CanRead, Is.False);
    }

    [Test]
    public void AwaitableDefaultLoadExposesFailureAndDisposesReader()
    {
        var reader = new Mock<IReplayFileReader>();
        var client = new Mock<IBaseClient>();
        client.SetupGet(c => c.RunLevel).Returns(ClientRunLevel.Connected);
        var manager = new ReplayLoadManager();
        typeof(ReplayLoadManager).GetField("_client", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, client.Object);

        Assert.That(async () => await manager.LoadAndStartReplayWithOverrideAsync(reader.Object),
            Throws.Exception.With.Message.Contains("Invalid runlevel"));
        reader.Verify(r => r.Dispose(), Times.Once);
    }

    [Test]
    public async Task AwaitableLoadStillHonorsOverrideOwnership()
    {
        var reader = new Mock<IReplayFileReader>();
        var manager = new ReplayLoadManager();
        IReplayFileReader? received = null;
        manager.LoadOverride += r => received = r;

        await manager.LoadAndStartReplayWithOverrideAsync(reader.Object);

        Assert.That(received, Is.SameAs(reader.Object));
        reader.Verify(r => r.Dispose(), Times.Never);
    }

    [Test]
    public void AwaitableLoadExposesOverrideFailureAndDisposesReader()
    {
        var reader = new Mock<IReplayFileReader>();
        var manager = new ReplayLoadManager();
        manager.LoadOverride += _ => throw new InvalidOperationException("Override rejected reader");

        Assert.That(async () => await manager.LoadAndStartReplayWithOverrideAsync(reader.Object),
            Throws.TypeOf<InvalidOperationException>());
        reader.Verify(r => r.Dispose(), Times.Once);
    }
}
