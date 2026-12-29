using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Robust.Shared.Tests.Resources
{
    [TestFixture]
    [TestOf(typeof(WritableDirProvider))]
    internal sealed class WritableDirProviderTest
    {
        private string _testDirPath = default!;
        private DirectoryInfo _testDir = default!;
        private WritableDirProvider _dirProvider = default!;

        [OneTimeSetUp]
        public void Setup()
        {
            var tmpPath = Path.GetTempPath();
            var guid = Guid.NewGuid();
            _testDirPath = Path.Combine(tmpPath, guid.ToString());

            _testDir = Directory.CreateDirectory(_testDirPath);
            var subDir = Path.Combine(_testDirPath, "writable");

            _dirProvider = new WritableDirProvider(Directory.CreateDirectory(subDir), hideRootDir: false);
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            _testDir.Delete(true);
        }

        [Test]
        public void TestNoParentAccess()
        {
            File.WriteAllText(Path.Combine(_testDirPath, "dummy"), "foobar");

            // No, ../ does not work to read stuff in the parent dir.
            Assert.That(() => _dirProvider.ReadAllText(new ResPath("/../dummy")),
                Throws.InstanceOf<FileNotFoundException>());
        }

        [Test]
        public void TestNotRooted()
        {
            // Path must be rooted.
            Assert.That(() => _dirProvider.OpenRead(new ResPath("foo.bar")),
                Throws.InstanceOf<ArgumentException>());
        }

        [Test]
        public void TestParentAccessClamped()
        {
            File.WriteAllText(Path.Combine(_testDirPath, "dummy"), "foobar");

            _dirProvider.WriteAllText(new ResPath("/dummy"), "pranked");

            // ../ should get clamped to /.
            Assert.That(_dirProvider.ReadAllText(new ResPath("/../dummy")), Is.EqualTo("pranked"));
        }

        [Test]
        [TestCase("/foo.exe")]
        [TestCase("/foo.png.lnk")]
        [TestCase("/foo.EXE")]
        [TestCase("/foo.exe.")]
        [TestCase("/desktop.ini")]
        [TestCase("/foo.txt:bar.txt")]
        [TestCase("/PROTEC~1.TOML")]
        [TestCase("/foo.app/foo.txt")]
        [TestCase("/NUL.txt")]
        [TestCase("/con.TXT")]
        [TestCase("/aux.log")]
        [TestCase("/LPT¹.txt")]
        [TestCase("/COM2.backup.txt")]
        [TestCase("/CON .txt")]
        [TestCase("/CONOUT$.txt")]
        [TestCase("/foo.{21EC2020-3AEA-1069-A2DD-08002B30309D}/foo.txt")]
        public void TestUnsafeNamesBlocked(string path)
        {
            var provider = MakeRestricted();
            provider.WriteAllText(new ResPath("/safe.txt"), "foo");

            Assert.Multiple(() =>
            {
                Assert.That(() => provider.WriteAllText(new ResPath(path), "foo"), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.CreateDir(new ResPath(path)), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.Rename(new ResPath("/safe.txt"), new ResPath(path)), Throws.InstanceOf<ArgumentException>());
            });
        }

        [Test]
        [TestCase("/foo")]
        [TestCase("/foo.png")]
        [TestCase("/foo.PNG")]
        [TestCase("/foo.bar.zip")]
        [TestCase("/foo.2026")]
        public void TestSafeNamesAllowed(string path)
        {
            var provider = MakeRestricted();
            provider.WriteAllText(new ResPath(path), "foo");
            Assert.That(provider.ReadAllText(new ResPath(path)), Is.EqualTo("foo"));
        }

        [Test]
        public void TestCannotOpenUnsafeExistingSubdirectory()
        {
            var provider = MakeRestricted();
            // Make the unsafe directory from outside the restricted API.
            Directory.CreateDirectory(Path.Combine(provider.RootDir, "package.app", "sub"));
            Assert.That(() => provider.OpenSubdirectory(new ResPath("/package.app")),
                Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.OpenSubdirectory(new ResPath("/package.app/sub")),
                Throws.InstanceOf<ArgumentException>());

            provider.CreateDir(new ResPath("/safe"));
            var sub = provider.OpenSubdirectory(new ResPath("/safe"));
            sub.WriteAllText(new ResPath("/allowed.txt"), "okay");
            Assert.That(provider.ReadAllText(new ResPath("/safe/allowed.txt")), Is.EqualTo("okay"));
        }

        [Test]
        public void TestProtectedFileCannotBecomeDirectory()
        {
            var provider = MakeRestricted(new ResPath("/client_config.toml"), new ResPath("/soundfonts/"));
            Assert.That(() => provider.CreateDir(new ResPath("/client_config.toml")), Throws.InstanceOf<ArgumentException>());
            Assert.That(() => provider.CreateDir(new ResPath("/CLIENT_CONFIG.toml/")), Throws.InstanceOf<ArgumentException>());
            Assert.That(provider.Exists(new ResPath("/client_config.toml")), Is.False);
            Assert.That(() => provider.CreateDir(new ResPath("/soundfonts")), Throws.Nothing);
            Assert.That(provider.IsDir(new ResPath("/soundfonts")), Is.True);
            Assert.That(() => provider.CreateDir(new ResPath("/soundfonts/sub")), Throws.InstanceOf<ArgumentException>());
        }

        [Test]
        public void TestUnrestrictedNamesAllowed()
        {
            Assert.That(() => _dirProvider.WriteAllText(new ResPath("/foo.exe"), "foo"), Throws.Nothing);
        }

        [Test]
        public void TestProtectedPaths()
        {
            var provider = MakeRestricted(new ResPath("/protected.toml"), new ResPath("/dir/"));
            File.WriteAllText(Path.Combine(provider.RootDir, "protected.toml"), "foo");

            // Needs to be possible for engine code.
            provider.CreateDir(new ResPath("/dir"));

            Assert.Multiple(() =>
            {
                foreach (var path in new[] { "/protected.toml", "/PROTECTED.toml", "/dir/foo.txt", "/dir/../protected.toml" })
                {
                    Assert.That(() => provider.WriteAllText(new ResPath(path), "bar"), Throws.InstanceOf<ArgumentException>());
                }

                Assert.That(() => provider.Delete(new ResPath("/protected.toml")), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.OpenSubdirectory(ResPath.Root).WriteAllText(new ResPath("/protected.toml"), "bar"),
                    Throws.InstanceOf<ArgumentException>());
                Assert.That(provider.ReadAllText(new ResPath("/protected.toml")), Is.EqualTo("foo"));
            });
        }

        [Test]
        [TestCase("/protected.toml")]
        [TestCase("/PROTECTED.toml")]
        [TestCase("/PROTEC~1.TOM")]
        [TestCase("/dir/foo.txt")]
        [TestCase("/dir")]
        [TestCase("/")]
        public void TestProtectedPathsNotRemovable(string path)
        {
            var provider = MakeRestricted(new ResPath("/protected.toml"), new ResPath("/dir/"));
            var file = Path.Combine(provider.RootDir, "protected.toml");
            var dirFile = Path.Combine(provider.RootDir, "dir", "foo.txt");
            File.WriteAllText(file, "foo");
            Directory.CreateDirectory(Path.Combine(provider.RootDir, "dir"));
            File.WriteAllText(dirFile, "foo");

            Assert.Multiple(() =>
            {
                Assert.That(() => provider.Rename(new ResPath(path), new ResPath("/moved.txt")), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.Delete(new ResPath(path)), Throws.InstanceOf<ArgumentException>());
                Assert.That(file, Does.Exist);
                Assert.That(dirFile, Does.Exist);
            });
        }

        [Test]
        public void TestUnprotectedPathsRemovable()
        {
            var provider = MakeRestricted(new ResPath("/protected.toml"));
            provider.CreateDir(new ResPath("/other"));
            provider.WriteAllText(new ResPath("/foo.txt"), "foo");
            provider.Rename(new ResPath("/foo.txt"), new ResPath("/other/bar.txt"));
            Assert.That(provider.Exists(new ResPath("/other/bar.txt")));

            provider.Delete(new ResPath("/other"));
            Assert.That(provider.Exists(new ResPath("/other")), Is.False);
        }

        // Use only benign targets inside the fixture. Even an ordinary in-tree link is
        // rejected for mutation rather than trying to infer the intent of its target.
        [TestCase(true)]
        [TestCase(false)]
        public void RestrictedMutationsRejectExistingDirectoryLinks(bool hideRoot)
        {
            var root = Directory.CreateDirectory(Path.Combine(_testDirPath, Guid.NewGuid().ToString()));
            // Explicit protected paths also restrict providers whose root is visible.
            var provider = new WritableDirProvider(root, hideRoot, new ResPath("/settings.toml"));
            var target = root.CreateSubdirectory("plain");
            File.WriteAllText(Path.Combine(target.FullName, "note.txt"), "sample");
            provider.WriteAllText(new ResPath("/other.txt"), "other");
            CreateTestLink(Path.Combine(root.FullName, "link"), target.FullName, directory: true);

            var note = new ResPath("/link/note.txt");
            var other = new ResPath("/other.txt");
            Assert.Multiple(() =>
            {
                Assert.That(() => provider.Delete(note), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.Rename(note, new ResPath("/moved.txt")), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.Rename(other, new ResPath("/link/new.txt")), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.CreateDir(new ResPath("/link/sub")), Throws.InstanceOf<ArgumentException>());
                Assert.That(() => provider.OpenSubdirectory(new ResPath("/link")), Throws.InstanceOf<ArgumentException>());
                Assert.That(File.ReadAllText(Path.Combine(target.FullName, "note.txt")), Is.EqualTo("sample"));
            });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RestrictedWritesRejectFileLinksIncludingDanglingOnes(bool existingTarget)
        {
            var provider = MakeRestricted();
            var target = Path.Combine(provider.RootDir, "ordinary.txt");
            if (existingTarget)
                File.WriteAllText(target, "sample");
            CreateTestLink(Path.Combine(provider.RootDir, "link.txt"), target, directory: false);

            Assert.That(() => provider.WriteAllText(new ResPath("/link.txt"), "changed"), Throws.InstanceOf<ArgumentException>());
            Assert.That(File.Exists(target), Is.EqualTo(existingTarget));
            if (existingTarget)
                Assert.That(File.ReadAllText(target), Is.EqualTo("sample"));
        }

        [Test]
        public void SubproviderRechecksItsOwnRoot()
        {
            var provider = MakeRestricted();
            var subDir = Directory.CreateDirectory(Path.Combine(provider.RootDir, "sub"));
            var sub = provider.OpenSubdirectory(new ResPath("/sub"));
            subDir.Delete();
            var plain = Directory.CreateDirectory(Path.Combine(provider.RootDir, "plain"));
            CreateTestLink(subDir.FullName, plain.FullName, directory: true);
            Assert.That(() => sub.CreateDir(new ResPath("/sample")), Throws.InstanceOf<ArgumentException>());
        }

        [Test]
        public void UnrestrictedProviderStillSupportsLinkedDirectories()
        {
            var root = Directory.CreateDirectory(Path.Combine(_testDirPath, Guid.NewGuid().ToString()));
            var provider = new WritableDirProvider(root, hideRootDir: false);
            var plain = root.CreateSubdirectory("plain");
            CreateTestLink(Path.Combine(root.FullName, "link"), plain.FullName, directory: true);
            provider.OpenSubdirectory(new ResPath("/link")).WriteAllText(new ResPath("/sample.txt"), "okay");
            Assert.That(File.ReadAllText(Path.Combine(plain.FullName, "sample.txt")), Is.EqualTo("okay"));
        }

        private static void CreateTestLink(string path, string target, bool directory)
        {
            try
            {
                if (directory)
                    Directory.CreateSymbolicLink(path, target);
                else
                    File.CreateSymbolicLink(path, target);
            }
            catch (Exception e) when (OperatingSystem.IsWindows() && (e.HResult & 0xFFFF) == 1314)
            {
                Assert.Ignore("This Windows account lacks the privilege to create symbolic links.");
            }
        }

        [Test]
        public void TestExceptionsHideRealPath()
        {
            var provider = MakeRestricted();

            var file = Assert.Throws<FileNotFoundException>(() => provider.OpenRead(new ResPath("/missing.txt")))!;
            var dir = Assert.Throws<DirectoryNotFoundException>(() => provider.OpenRead(new ResPath("/missing/foo.txt")))!;

            Assert.That(file.ToString() + file.FileName + dir, Does.Not.Contain(provider.RootDir.TrimEnd(Path.DirectorySeparatorChar)));
        }

        private WritableDirProvider MakeRestricted(params ResPath[] protectedPaths)
        {
            var dir = Directory.CreateDirectory(Path.Combine(_testDirPath, Guid.NewGuid().ToString()));
            return new WritableDirProvider(dir, hideRootDir: true, protectedPaths);
        }
    }
}
