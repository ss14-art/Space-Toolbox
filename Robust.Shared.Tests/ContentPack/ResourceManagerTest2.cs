using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Robust.Shared.Tests.ContentPack;

[TestFixture]
[TestOf(typeof(ResourceManager))]
[Parallelizable(ParallelScope.All)]
internal sealed class ResourceManagerTest2
{
    [Test]
    public void TestMemoryRootReadFiles()
    {
        var (_, res) = CreateRes();

        var testRoot = new MemoryContentRoot();
        testRoot.AddOrUpdateFile(new ResPath("/a.txt"), "a"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/b.txt"), "b"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/c.txt"), "c"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/d/foo.txt"), "foo"u8.ToArray());

        res.AddRoot(new ResPath("/"), testRoot);

        Assert.Multiple(() =>
        {
            Assert.That(res.ContentFileReadAllText("/a.txt"), Is.EqualTo("a"));
            Assert.That(res.ContentFileReadAllText("/b.txt"), Is.EqualTo("b"));
            Assert.That(res.ContentFileReadAllText("/c.txt"), Is.EqualTo("c"));
            Assert.That(res.ContentFileReadAllText("/d/foo.txt"), Is.EqualTo("foo"));
        });
    }

    [Test]
    public void TestMemoryRootGetDirectoryEntries()
    {
        var (_, res) = CreateRes();

        var testRoot = new MemoryContentRoot();
        testRoot.AddOrUpdateFile(new ResPath("/a.txt"), "a"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/b.txt"), "b"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/c.txt"), "c"u8.ToArray());
        testRoot.AddOrUpdateFile(new ResPath("/d/foo.txt"), "foo"u8.ToArray());

        res.AddRoot(new ResPath("/"), testRoot);

        Assert.Multiple(() =>
        {
            Assert.That(res.ContentGetDirectoryEntries(new ResPath("/")), Is.EquivalentTo(new[]
            {
                "a.txt",
                "b.txt",
                "c.txt",
                "d/"
            }));

            // Listing should work both with and without a trailing /
            Assert.That(res.ContentGetDirectoryEntries(new ResPath("/d")), Is.EquivalentTo(new[]
            {
                "foo.txt"
            }));

            Assert.That(res.ContentGetDirectoryEntries(new ResPath("/d/")), Is.EquivalentTo(new[]
            {
                "foo.txt"
            }));
        });
    }

    /// <summary>
    /// Test that a mount path is properly shown as a directory entry.
    /// </summary>
    [Test]
    public void TestGetDirectoryEntriesTwoMounts()
    {
        var (_, res) = CreateRes();

        var testRoot = new MemoryContentRoot();
        testRoot.AddOrUpdateFile(new ResPath("foo.txt"), Array.Empty<byte>());
        testRoot.AddOrUpdateFile(new ResPath("bar/foo.txt"), Array.Empty<byte>());

        res.AddRoot(new ResPath("/"), testRoot);
        res.AddRoot(new ResPath("/second"), testRoot);
        res.AddRoot(new ResPath("/third/fourth"), testRoot);

        Assert.That(res.ContentGetDirectoryEntries(new ResPath("/")), Is.EquivalentTo(new []
        {
            "foo.txt",
            "bar/",
            "second/",
            "third/"
        }));
    }

    [Test]
    public void TestVirtualUserDataKeepsProtectedPaths()
    {
        var (deps, res) = CreateRes();
        // Initialize normally so the test exercises the real manager's virtual provider.
        var def = CVars.ResStreamSeekMode;
        deps.Resolve<IConfigurationManager>().RegisterCVar(def.Name, def.DefaultValue, def.Flags);
        res.Initialize(null, hideUserDataDir: true,
            new ResPath("/client_config.toml"), new ResPath("/soundfonts/"));
        var provider = res.UserData;

        Assert.Multiple(() =>
        {
            Assert.That(() => provider.WriteAllText(new ResPath("/client_config.toml"), "bad"), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.CreateDir(new ResPath("/client_config.toml")), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.CreateDir(new ResPath("/soundfonts")), Throws.Nothing);
            Assert.That(() => provider.CreateDir(new ResPath("/soundfonts/sub")), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.Delete(new ResPath("/soundfonts")), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.Delete(ResPath.Root), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.WriteAllText(new ResPath("/SOUNDFONTS/blocked.txt"), "bad"), Throws.InstanceOf<ArgumentException>());

            var subprovider = provider.OpenSubdirectory(new ResPath("/soundfonts"));
            Assert.That(() => subprovider.WriteAllText(new ResPath("/blocked.txt"), "bad"), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => subprovider.Delete(ResPath.Root), Throws.InstanceOf<ArgumentException>());

            provider.WriteAllText(new ResPath("/allowed.txt"), "okay");
            Assert.That(() => provider.Rename(new ResPath("/allowed.txt"), new ResPath("/client_config.toml")), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.Rename(new ResPath("/soundfonts"), new ResPath("/old")), Throws.InstanceOf<ArgumentException>());
            Assert.That(provider.ReadAllText(new ResPath("/allowed.txt")), Is.EqualTo("okay"));

            // FileAccess.Read must not expose a writable stream.
            using var stream = provider.Open(new ResPath("/allowed.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.That(stream.CanWrite, Is.False);
            Assert.That(() => stream.WriteByte(42), Throws.InstanceOf<NotSupportedException>());
            Assert.That(provider.ReadAllText(new ResPath("/allowed.txt")), Is.EqualTo("okay"));
        });
    }

    private static (IDependencyCollection, IResourceManagerInternal) CreateRes()
    {
        var deps = new DependencyCollection();
        deps.Register<IResourceManager, ResourceManager>();
        deps.Register<IResourceManagerInternal, ResourceManager>();
        deps.Register<IConfigurationManager, ConfigurationManager>();
        deps.Register<ILogManager, LogManager>();
        deps.Register<IGameTiming, GameTiming>();

        deps.BuildGraph();
        return (deps, deps.Resolve<IResourceManagerInternal>());
    }
}
