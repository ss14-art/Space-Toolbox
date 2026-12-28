using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Moq;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Reflection;
using Robust.Shared.Utility;

namespace Robust.Shared.Tests.ContentPack;

[TestFixture]
[TestOf(typeof(ModLoader))]
internal sealed class ModLoaderSnapshotTest
{
    [TestCase(true)]
    [TestCase(false)]
    public void SandboxedModulesLoadVerifiedSnapshot(bool useLoadContext)
    {
        var name = "Content.SnapshotTest" + Guid.NewGuid().ToString("N");
        var bytes = MakeAssembly(name);
        var path = new ResPath($"/Assemblies/{name}.dll");
        var resource = new Mock<IResourceManagerInternal>();
        resource.Setup(r => r.ContentFileRead(path)).Returns(() => new MemoryStream(bytes, writable: false));
        // A sandboxed batch should never ask for the disk path: its VFS bytes were already verified.
        string? diskPath = null;
        resource.Setup(r => r.TryGetDiskFilePath(path, out diskPath))
            .Throws(new InvalidOperationException("Sandboxed load must use the verified snapshot"));

        using var loader = CreateLoader(useLoadContext, resource.Object);

        // Emulate ContentStart, where the entry assembly has already been loaded by the host.
        Assembly? preloaded = null;
        if (!useLoadContext)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            preloaded = AssemblyLoadContext.Default.LoadFromStream(stream);
        }

        Assert.That(loader.TryLoadModules([path]), Is.True);
        var loaded = loader.GetAssembly(name);
        Assert.That(loaded.GetType("Content.SnapshotTest.Marker"), Is.Not.Null);
        if (preloaded != null)
            Assert.That(loaded, Is.SameAs(preloaded));
        else
            Assert.That(AssemblyLoadContext.GetLoadContext(loaded), Is.Not.SameAs(AssemblyLoadContext.Default));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SandboxedDiskLoadCannotSkipVerification(bool useLoadContext)
    {
        var name = "DisallowedSnapshotTest" + Guid.NewGuid().ToString("N");
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, MakeAssembly(name));
            using var loader = CreateLoader(useLoadContext, Mock.Of<IResourceManagerInternal>());
            Assert.That(() => loader.LoadGameAssembly(path, skipVerify: true), Throws.TypeOf<TypeCheckFailedException>());
            Assert.That(loader.LoadedModules, Is.Empty);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static ModLoader CreateLoader(bool useLoadContext, IResourceManagerInternal resource)
    {
        var deps = new DependencyCollection();
        deps.RegisterInstance<IResourceManagerInternal>(resource);
        deps.RegisterInstance<IReflectionManager>(Mock.Of<IReflectionManager>());
        deps.Register<ILogManager, LogManager>();
        deps.Register<IModLoaderInternal, ModLoader>();
        deps.BuildGraph();
        var loader = (ModLoader)deps.Resolve<IModLoaderInternal>();
        loader.SetUseLoadContext(useLoadContext);
        loader.SetEnableSandboxing(true);
        return loader;
    }

    private static byte[] MakeAssembly(string name)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString(name), new Version(1, 0, 0, 0), default, default, 0, AssemblyHashAlgorithm.None);
        var runtimeName = Assembly.Load("System.Runtime").GetName();
        var runtime = metadata.AddAssemblyReference(metadata.GetOrAddString(runtimeName.Name!), runtimeName.Version!,
            default, metadata.GetOrAddBlob(runtimeName.GetPublicKeyToken()!), default, default);
        var objectType = metadata.AddTypeReference(runtime, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));
        var field = MetadataTokens.FieldDefinitionHandle(1);
        var method = MetadataTokens.MethodDefinitionHandle(1);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, field, method);
        metadata.AddTypeDefinition(TypeAttributes.Public, metadata.GetOrAddString("Content.SnapshotTest"),
            metadata.GetOrAddString("Marker"), objectType, field, method);

        var blob = new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder())
            .Serialize(blob);
        return blob.ToArray();
    }
}
