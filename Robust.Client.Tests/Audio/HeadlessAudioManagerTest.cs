using NUnit.Framework;
using Robust.Client.Audio;
using Robust.Shared.Audio.Sources;

namespace Robust.Client.Tests.Audio;

[TestFixture]
public sealed class HeadlessAudioManagerTest
{
    [Test]
    public void TwoSourcesOfTheSameStreamHaveIndependentGain()
    {
        var manager = new HeadlessAudioManager();
        using var stream = manager.LoadAudioRaw(new short[1], 1, 8000);
        using var first = manager.CreateAudioSource(stream);
        first.Gain = 0.5f;
        first.ClientGain = 0.25f;

        using var second = manager.CreateAudioSource(stream);
        Assert.That(second.ClientGain, Is.EqualTo(1f));
        second.Gain = 0.75f;
        second.ClientGain = 0.5f;

        Assert.That(first.ClientGain, Is.EqualTo(0.25f));
        Assert.That(first.Gain, Is.EqualTo(0.5f));
        Assert.That(first.FinalGain, Is.EqualTo(0.125f));
        Assert.That(second.FinalGain, Is.EqualTo(0.375f));
    }

    [Test]
    public void BufferedSourcesHaveIndependentState()
    {
        var manager = new HeadlessAudioManager();
        // The buffered interface is internal to Robust.Shared, while IAudioSource is public.
        var create = typeof(HeadlessAudioManager).GetMethod("CreateBufferedAudioSource")!;
        using var first = (IAudioSource) create.Invoke(manager, new object[] { 2, false })!;
        using var second = (IAudioSource) create.Invoke(manager, new object[] { 2, false })!;
        first.ClientGain = 0.25f;
        second.ClientGain = 0.5f;
        Assert.That(first.ClientGain, Is.EqualTo(0.25f));
        Assert.That(second.ClientGain, Is.EqualTo(0.5f));
    }

}
