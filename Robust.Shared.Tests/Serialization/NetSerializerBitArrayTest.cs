using System.Collections;
using System.Text;
using NetSerializer;
using NUnit.Framework;
using Robust.Shared.Serialization;

namespace Robust.Shared.Tests.Serialization;

[Parallelizable(ParallelScope.All)]
[TestFixture, TestOf(typeof(NetBitArraySerializer))]
internal sealed class NetSerializerBitArrayTest
{
    // Test that BitArray serialization matches the behavior before .NET 10
    // This test can be removed in future RT versions.

    [Test]
    [TestCase("little creature, have you ever heard about gay people?",
        "AgAP2KWjxw7YlYOyDOSVi8YO6smrxgXAoIvmDsqByfcN6oGp5g7KyYOCDcqFk8cMwIST9g3q0YPyDMLlg4IOyr2Dxw3K/QHgBg==")]
    [TestCase("", "AgABAA==")]
    public void Test(string testData, string expected)
    {
        var bitData = Encoding.UTF8.GetBytes(testData);
        var bitArray = new BitArray(bitData);

        var serializer = new Serializer([typeof(BitArray)],
            new Settings
            {
                CustomTypeSerializers = [new NetBitArraySerializer()]
            });

        var stream = new MemoryStream();
        serializer.Serialize(stream, bitArray);

        var base64 = Convert.ToBase64String(stream.ToArray());

        TestContext.Out.WriteLine(base64);

        Assert.That(base64, Is.EqualTo(expected));

        stream.Position = 0;
        var newBitArray = (BitArray)serializer.Deserialize(stream);

        Assert.That(newBitArray, Is.EquivalentTo(bitArray));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Unset(bool validateBackingLength)
    {
        var bitArray = new BitArray(16);

        var serializer = new Serializer([typeof(BitArray)],
            new Settings
            {
                CustomTypeSerializers = [new NetBitArraySerializer(validateBackingLength)]
            });

        var stream = new MemoryStream();
        serializer.Serialize(stream, bitArray);

        var base64 = Convert.ToBase64String(stream.ToArray());

        TestContext.Out.WriteLine(base64);

        Assert.That(base64, Is.EqualTo("AgACACA="));

        stream.Position = 0;
        var newBitArray = (BitArray)serializer.Deserialize(stream);

        Assert.That(newBitArray, Is.EquivalentTo(bitArray));
    }

    [Test]
    public void TestClass()
    {
        var obj = new FooBar
        {
            Real = 0x3005,
            Heck = "omg",
            Wawa = new BitArray("I miss my wife"u8.ToArray())
        };

        var serializer = new Serializer([typeof(BitArray), typeof(FooBar)],
            new Settings
            {
                CustomTypeSerializers = [new NetBitArraySerializer()]
            });

        var stream = new MemoryStream();
        serializer.Serialize(stream, obj);

        var base64 = Convert.ToBase64String(stream.ToArray());

        TestContext.Out.WriteLine(base64);

        Assert.That(base64, Is.EqualTo("AgQDb21nisABAwAFkoHplg3mzYPSDfKBuZcNzJUD4AE="));

        stream.Position = 0;
        var newObject = (FooBar)serializer.Deserialize(stream);

        Assert.Multiple(() =>
        {
            Assert.That(newObject.Real, Is.EqualTo(obj.Real));
            Assert.That(newObject.Heck, Is.EqualTo(obj.Heck));
            Assert.That(newObject.Wawa, Is.EquivalentTo(obj.Wawa));
        });
    }

    [Test]
    public void DefaultReaderKeepsLegacyZeroExtension()
    {
        var serializer = new Serializer([typeof(BitArray)],
            new Settings { CustomTypeSerializers = [new NetBitArraySerializer()] });
        using var stream = new MemoryStream();
        serializer.SerializeDirect(stream, 0);
        serializer.SerializeDirect(stream, new[] { -1 });
        serializer.SerializeDirect(stream, 33);
        stream.Position = 0;

        serializer.DeserializeDirect(stream, out BitArray bits);
        Assert.That(bits.Length, Is.EqualTo(33));
        Assert.That(bits[31], Is.True);
        Assert.That(bits[32], Is.False);
    }

    [Test]
    [TestCase(0, -1)]
    [TestCase(0, 1)]
    [TestCase(1, 33)]
    [TestCase(1, int.MaxValue)]
    [TestCase(-1, 0)]
    public void RejectInconsistentBackingArray(int arrayLength, int bitLength)
    {
        var serializer = new Serializer([typeof(BitArray)],
            new Settings { CustomTypeSerializers = [new NetBitArraySerializer(validateBackingLength: true)] });
        using var stream = new MemoryStream();
        serializer.SerializeDirect(stream, 0); // _version
        serializer.SerializeDirect<int[]?>(stream, arrayLength < 0 ? null : new int[arrayLength]);
        serializer.SerializeDirect(stream, bitLength);
        stream.Position = 0;

        Assert.Throws<InvalidOperationException>(() => serializer.DeserializeDirect(stream, out BitArray _));
    }

    [Test]
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(1, 32)]
    [TestCase(2, 33)]
    [TestCase(2, 64)]
    [TestCase(4, 1)] // Legacy clients may keep unused backing capacity after shrinking.
    public void AcceptValidBackingCapacity(int arrayLength, int bitLength)
    {
        var serializer = new Serializer([typeof(BitArray)],
            new Settings { CustomTypeSerializers = [new NetBitArraySerializer(validateBackingLength: true)] });
        using var stream = new MemoryStream();
        var array = Enumerable.Repeat(0x12345678, arrayLength).ToArray();
        serializer.SerializeDirect(stream, 0);
        serializer.SerializeDirect(stream, array);
        serializer.SerializeDirect(stream, bitLength);
        stream.Position = 0;

        serializer.DeserializeDirect(stream, out BitArray actual);
        var expected = new BitArray(array) { Length = bitLength };
        Assert.That(actual.Cast<bool>(), Is.EqualTo(expected.Cast<bool>()));
    }

    [Serializable]
    private sealed class FooBar
    {
        public required int Real;
        public required string Heck;
        public required BitArray Wawa;
    }
}
