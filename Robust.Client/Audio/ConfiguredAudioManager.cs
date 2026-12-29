using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Sources;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Robust.Client.Audio;

/// <summary>
/// Selects the audio implementation once startup configuration is available. Registering this in
/// IoC avoids probing the default device before the user's configured device is known.
/// </summary>
internal sealed class ConfiguredAudioManager : IAudioInternal
{
    [Dependency] private AudioManager _openAl = default!;
    [Dependency] private HeadlessAudioManager _headless = default!;

    private IAudioInternal? _implementation;
    private IAudioInternal Audio => _implementation ?? _headless;

    public void InitializePostWindowing()
    {
        if (_openAl.TryInitializePostWindowing())
        {
            _implementation = _openAl;
            return;
        }

        _implementation = _headless;
        _headless.InitializePostWindowing();
    }

    public void Shutdown() => Audio.Shutdown();
    public void FlushALDisposeQueues() => Audio.FlushALDisposeQueues();
    public void FrameUpdate(float frameTime) => Audio.FrameUpdate(frameTime);
    public IReadOnlyList<string> GetAudioDevices() => Audio.GetAudioDevices();
    public string? GetDefaultAudioDevice() => Audio.GetDefaultAudioDevice();
    public IAudioSource? CreateAudioSource(AudioStream stream) => Audio.CreateAudioSource(stream);
    public IBufferedAudioSource? CreateBufferedAudioSource(int buffers, bool floatAudio = false) =>
        Audio.CreateBufferedAudioSource(buffers, floatAudio);
    public void SetVelocity(Vector2 velocity) => Audio.SetVelocity(velocity);
    public void SetPosition(Vector2 position) => Audio.SetPosition(position);
    public void SetRotation(Angle angle) => Audio.SetRotation(angle);
    public void SetAttenuation(Attenuation attenuation) => Audio.SetAttenuation(attenuation);
    public void SetDopplerFactor(float factor) => Audio.SetDopplerFactor(factor);
    public void Remove(AudioStream stream) => Audio.Remove(stream);
    public void StopAllAudio() => Audio.StopAllAudio();
    public void SetZOffset(float f) => Audio.SetZOffset(f);
    public void _checkAlError(string callerMember = "", int callerLineNumber = -1) =>
        Audio._checkAlError(callerMember, callerLineNumber);
    public float GetAttenuationGain(float distance, float rolloffFactor, float referenceDistance, float maxDistance) =>
        Audio.GetAttenuationGain(distance, rolloffFactor, referenceDistance, maxDistance);
    public AudioStream LoadAudioOggVorbis(Stream stream, string? name = null) => Audio.LoadAudioOggVorbis(stream, name);
    public AudioStream LoadAudioWav(Stream stream, string? name = null) => Audio.LoadAudioWav(stream, name);
    public AudioStream LoadAudioRaw(ReadOnlySpan<short> samples, int channels, int sampleRate, string? name = null) =>
        Audio.LoadAudioRaw(samples, channels, sampleRate, name);
    public float BaseGain => Audio.BaseGain;
    public float FadeGain => Audio.FadeGain;
    public void SetMasterGain(float gain) => Audio.SetMasterGain(gain);
}
