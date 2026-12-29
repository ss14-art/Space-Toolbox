using System.Reflection;
using Moq;
using NUnit.Framework;
using Robust.Client.Audio;
using Robust.Client.Audio.Sources;
using Robust.Shared.Log;

namespace Robust.Client.Tests.Audio;

[TestFixture]
public sealed class AudioStartupTest
{
    [Test]
    public void ConfiguredDeviceSucceedsEvenWhenDefaultWouldFail()
    {
        var attempts = new List<string?>();
        Assert.That(AudioManager.TryConfiguredDevice("Preferred", name =>
        {
            attempts.Add(name);
            return name == "Preferred";
        }), Is.True);
        Assert.That(attempts, Is.EqualTo(new[] { "Preferred" }));
    }

    [Test]
    public void FailedConfiguredDeviceFallsBackToDefault()
    {
        var attempts = new List<string?>();
        Assert.That(AudioManager.TryConfiguredDevice("Missing", name =>
        {
            attempts.Add(name);
            return name == null;
        }), Is.True);
        Assert.That(attempts, Is.EqualTo(new string?[] { "Missing", null }));
    }

    [Test]
    public void NoWorkingDeviceReturnsFalse()
    {
        var attempts = new List<string?>();
        Assert.That(AudioManager.TryConfiguredDevice("", name =>
        {
            attempts.Add(name);
            return false;
        }), Is.False);
        Assert.That(attempts, Is.EqualTo(new string?[] { null }));
    }

    [Test]
    public void UnavailableInPlaceSwitchPreservesRegisteredSource()
    {
        // A null native device exercises the unsupported-reopen path without depending on hardware.
        var manager = new AudioManager { OpenALSawmill = Mock.Of<ISawmill>() };
        using var source = new TestAudioSource(manager);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var sources = (Dictionary<int, WeakReference<BaseAudioSource>>) typeof(AudioManager)
            .GetField("_audioSources", instance)!.GetValue(manager)!;
        sources.Add(1, new WeakReference<BaseAudioSource>(source));

        typeof(AudioManager).GetMethod("SwitchAudioDevice", instance)!.Invoke(manager, ["Missing"]);

        Assert.That(sources, Does.ContainKey(1));
        Assert.That(source.Gain, Is.EqualTo(1f));
    }

    [Test]
    public void DisposedGainAndVolumeThrow()
    {
        using var source = new TestAudioSource();
        Assert.That(source.Gain, Is.EqualTo(1f));
        source.Dispose();
        Assert.Multiple(() =>
        {
            Assert.Throws<ObjectDisposedException>(() => _ = source.Gain);
            Assert.Throws<ObjectDisposedException>(() => _ = source.Volume);
        });
    }

    // No native device is used for testing the managed disposal contract.
    private sealed class TestAudioSource : BaseAudioSource
    {
        public TestAudioSource(AudioManager? manager = null) : base(manager ?? new AudioManager(), 1)
        {
        }

        protected override void Dispose(bool disposing) => SourceHandle = -1;
    }
}
