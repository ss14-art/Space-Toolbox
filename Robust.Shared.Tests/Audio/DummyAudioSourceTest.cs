using NUnit.Framework;
using Robust.Shared.Audio.Sources;

namespace Robust.Shared.Tests.Audio;

[TestFixture]
public sealed class DummyAudioSourceTest
{
    [Test]
    public void VolumeAndGainShareState()
    {
        var source = new DummyAudioSource { Volume = 0f, ClientGain = 0.5f };
        Assert.That(source.Gain, Is.EqualTo(1f));
        Assert.That(source.FinalGain, Is.EqualTo(0.5f));
        source.Gain = 0.1f;
        Assert.That(source.Volume, Is.EqualTo(-10f).Within(1e-5f));
        source.Volume = -20f;
        Assert.That(source.Gain, Is.EqualTo(0.01f).Within(1e-6f));
        Assert.That(source.FinalGain, Is.EqualTo(0.005f).Within(1e-6f));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void NaNGainAndVolumeAreMuted(bool setVolume)
    {
        var source = new DummyAudioSource { Gain = 1f, ClientGain = 0.5f };
        if (setVolume)
            source.Volume = float.NaN;
        else
            source.Gain = float.NaN;

        Assert.That(source.Gain, Is.Zero);
        Assert.That(source.FinalGain, Is.Zero);

        source.Volume = 0f;
        Assert.That(source.FinalGain, Is.EqualTo(0.5f));
    }

    [Test]
    public void NaNClientGainIsMuted()
    {
        var source = new DummyAudioSource { Volume = 0f, ClientGain = float.NaN };
        Assert.That(source.ClientGain, Is.Zero);
        Assert.That(source.FinalGain, Is.Zero);

        source.ClientGain = 0.5f;
        Assert.That(source.FinalGain, Is.EqualTo(0.5f));
    }

    [TestCase(0f)]
    [TestCase(1f)]
    [TestCase(10f)]
    public void FinalGainIncludesNonEfxOcclusion(float occlusion)
    {
        var source = new DummyAudioSource { Gain = 0.8f, ClientGain = 0.5f, Occlusion = occlusion };
        Assert.That(source.FinalGain, Is.EqualTo(0.4f * MathF.Exp(-0.3f * occlusion)).Within(1e-6f));
    }
}
