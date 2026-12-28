using System.Buffers.Binary;
using System.Text;
using NUnit.Framework;
using Robust.Client.Audio.Midi;
using Robust.Shared.Utility;

namespace Robust.Client.Tests.Audio;

[TestFixture]
public sealed class MidiSoundfontPathTest
{
    [TestCase("/soundfonts/sound..font.sf2", true)]
    [TestCase("/soundfonts/subdir/font.sf2", true)]
    [TestCase("/soundfonts/../font.sf2", false)]
    [TestCase("/soundfonts/.. /font.sf2", false)]
    [TestCase("/soundfonts/subdir/../../font.sf2", false)]
    [TestCase("/soundfonts-other/font.sf2", false)]
    [TestCase("soundfonts/font.sf2", false)]
    public void UserSoundfontsMustStayInProtectedDirectory(string path, bool permitted)
    {
        Assert.That(MidiManager.IsUserSoundfontPath(new ResPath(path)), Is.EqualTo(permitted));
    }

    [Test]
    public void CompressedFlagIsRejectedUntilNativeDecoderIsFixed()
    {
        // Only a minimal sample header is needed to exercise the validator. It is never passed to native code.
        Assert.That(MidiManager.IsSafeSoundfont(SoundfontWithSampleType(1)), Is.True);
        Assert.That(MidiManager.IsSafeSoundfont(SoundfontWithSampleType(0x11)), Is.False);
    }

    private static byte[] SoundfontWithSampleType(ushort sampleType)
    {
        var header = new byte[46 * 2];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(44), sampleType);

        return Chunk("RIFF", Encoding.ASCII.GetBytes("sfbk"),
            Chunk("LIST", Encoding.ASCII.GetBytes("INFO")),
            Chunk("LIST", Encoding.ASCII.GetBytes("sdta"), Chunk("smpl", new byte[4])),
            Chunk("LIST", Encoding.ASCII.GetBytes("pdta"),
                Chunk("phdr"), Chunk("pbag"), Chunk("pmod"), Chunk("pgen"), Chunk("inst"), Chunk("ibag"),
                Chunk("imod"), Chunk("igen"), Chunk("shdr", header)));
    }

    private static byte[] Chunk(string id, params byte[][] contents)
    {
        var length = contents.Sum(part => part.Length);
        var chunk = new byte[8 + length];
        Encoding.ASCII.GetBytes(id).CopyTo(chunk, 0);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), length);
        var offset = 8;
        foreach (var part in contents)
        {
            part.CopyTo(chunk, offset);
            offset += part.Length;
        }

        return chunk;
    }
}
