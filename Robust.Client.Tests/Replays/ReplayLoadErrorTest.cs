using System.Reflection;
using Moq;
using NUnit.Framework;
using Robust.Client.Replays.Loading;
using Robust.Client.Timing;
using Robust.Shared.Log;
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
        Inject(manager, "_client", client.Object);

        Assert.That(async () => await manager.LoadAndStartReplayWithOverrideAsync(reader.Object),
            Throws.Exception.With.Message.Contains("Invalid runlevel"));
        reader.Verify(r => r.Dispose(), Times.Once);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MissingMetadataRestoresPreviousPause(bool wasPaused)
    {
        var reader = new Mock<IReplayFileReader>();
        var timing = new Mock<IClientGameTiming>();
        timing.SetupProperty(t => t.Paused, wasPaused);
        var client = new Mock<IBaseClient>();
        client.SetupGet(c => c.RunLevel).Returns(ClientRunLevel.SinglePlayerGame);
        var manager = new ReplayLoadManager();
        Inject(manager, "_client", client.Object);
        Inject(manager, "_timing", timing.Object);
        Inject(manager, "_sawmill", Mock.Of<ISawmill>());

        bool? pausedDuringRead = null;
        reader.Setup(r => r.Exists(It.IsAny<ResPath>())).Returns(() =>
        {
            pausedDuringRead = timing.Object.Paused;
            return false;
        });

        Assert.That(async () => await manager.LoadAndStartReplayWithOverrideAsync(reader.Object),
            Throws.Exception.With.Message.Contains("Failed to load yaml metadata"));
        Assert.That(pausedDuringRead, Is.True);
        Assert.That(timing.Object.Paused, Is.EqualTo(wasPaused));
        reader.Verify(r => r.Dispose(), Times.Once);
    }

    [Test]
    public void MultipleOverridesAreRejectedBeforeAnyReceivesTheReader()
    {
        var reader = new Mock<IReplayFileReader>();
        var manager = new ReplayLoadManager();
        IReplayFileReader? accepted = null;
        var secondCalled = false;
        manager.LoadOverride += r => accepted = r;
        manager.LoadOverride += _ =>
        {
            secondCalled = true;
            throw new InvalidOperationException("This subscriber must never run");
        };

        Assert.That(async () => await manager.LoadAndStartReplayWithOverrideAsync(reader.Object),
            Throws.TypeOf<InvalidOperationException>().With.Message.Contains("Only one"));
        Assert.That(accepted, Is.Null);
        Assert.That(secondCalled, Is.False);
        reader.Verify(r => r.Dispose(), Times.Once);
    }

    private static void Inject(ReplayLoadManager manager, string name, object value)
    {
        typeof(ReplayLoadManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, value);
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
