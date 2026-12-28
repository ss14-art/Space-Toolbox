using NUnit.Framework;
using Robust.Shared.Audio.Sources;

namespace Robust.Shared.Tests.Audio;

[TestFixture]
public sealed class DummyAudioSourceTest
{
    [TestCase(0f)]
    [TestCase(1f)]
    [TestCase(10f)]
    public void FinalGainIncludesNonEfxOcclusion(float occlusion)
    {
        var source = new DummyAudioSource { Gain = 0.8f, ClientGain = 0.5f, Occlusion = occlusion };
        Assert.That(source.FinalGain, Is.EqualTo(0.4f * MathF.Exp(-0.3f * occlusion)).Within(1e-6f));
    }
}
