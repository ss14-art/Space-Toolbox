using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Robust.Shared.Tests.Resources;

[TestFixture]
[TestOf(typeof(VirtualWritableDirProvider))]
internal sealed class VirtualWritableDirProviderTest
{
    [TestCase(FileMode.Create, FileAccess.Read)]
    [TestCase(FileMode.CreateNew, FileAccess.Read)]
    [TestCase(FileMode.Truncate, FileAccess.Read)]
    [TestCase(FileMode.Append, FileAccess.Read)]
    [TestCase(FileMode.Append, FileAccess.ReadWrite)]
    [TestCase(FileMode.Create, (FileAccess) 0)]
    [TestCase(FileMode.Create, (FileAccess) 6)]
    [TestCase((FileMode) 42, FileAccess.Write)]
    [TestCase(FileMode.Create, FileAccess.Write, (FileShare) 8)]
    public void InvalidOpenDoesNotChangeFiles(FileMode mode, FileAccess access, FileShare share = FileShare.None)
    {
        var provider = new VirtualWritableDirProvider();
        var existing = new ResPath("/existing.txt");
        var missing = new ResPath("/missing.txt");
        provider.WriteAllText(existing, "original");

        Assert.Multiple(() =>
        {
            Assert.That(() => provider.Open(existing, mode, access, share).Dispose(), Throws.InstanceOf<ArgumentException>());
            Assert.That(provider.ReadAllText(existing), Is.EqualTo("original"));
            Assert.That(() => provider.Open(missing, mode, access, share).Dispose(), Throws.InstanceOf<ArgumentException>());
            Assert.That(provider.Exists(missing), Is.False);
        });
    }

    [Test]
    public void ReadOnlyOpenOrCreateRemainsValid()
    {
        var provider = new VirtualWritableDirProvider();
        var path = new ResPath("/data.txt");

        using (var created = provider.Open(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read))
        {
            Assert.That(created.CanRead, Is.True);
            Assert.That(created.CanWrite, Is.False);
            Assert.That(created.Length, Is.Zero);
        }

        Assert.That(provider.Exists(path), Is.True);
        provider.WriteAllText(path, "preserved");
        using var opened = provider.Open(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
        using var reader = new StreamReader(opened);
        Assert.That(reader.ReadToEnd(), Is.EqualTo("preserved"));
    }
}
