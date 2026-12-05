using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Fh6ButtonIconsFix.Core.Archives;

namespace Fh6ButtonIconsFix.Core.Tests.Archives;

public class AlignedZipTests
{
    private static readonly IReadOnlyDictionary<string, byte[]> NoReplacements = new Dictionary<string, byte[]>();
    private static readonly IReadOnlyList<KeyValuePair<string, byte[]>> NoAdditions = [];

    private static byte[] Text(string s) => Encoding.ASCII.GetBytes(s);

    private static byte[] Noise(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    // ZipArchive output is not aligned, which is exactly what Rewrite must be able to consume.
    private static byte[] BuildUnaligned(params (string Name, byte[] Data, CompressionLevel Level)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data, level) in entries)
            {
                var entry = archive.CreateEntry(name, level);
                using var stream = entry.Open();
                stream.Write(data);
            }
        }
        return ms.ToArray();
    }

    private static byte[] Sample() => BuildUnaligned(
        ("b.txt", Text(new string('b', 5000)), CompressionLevel.Optimal),
        ("a/first.bin", Noise(9000, 1), CompressionLevel.Optimal),
        ("z.txt", Text("zzz"), CompressionLevel.Optimal));

    private static byte[] SampleAligned() => AlignedZip.Rewrite(Sample(), NoReplacements, NoAdditions);

    private static int FindCentralHeader(byte[] zip, int index)
    {
        int found = -1;
        for (int i = 0, seen = -1; i + 4 <= zip.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == 0x02014B50 && ++seen == index)
            {
                found = i;
                break;
            }
        }
        return found;
    }

    [Fact]
    public void Rewrite_PreservesNamesAndOrder_AndAppendsAdditionsAtTheEnd()
    {
        var additions = new[]
        {
            new KeyValuePair<string, byte[]>("new2.bin", Noise(100, 5)),
            new KeyValuePair<string, byte[]>("new1.bin", Noise(200, 6)),
        };

        var result = AlignedZip.Rewrite(Sample(), NoReplacements, additions);

        Assert.Equal(new[] { "b.txt", "a/first.bin", "z.txt", "new2.bin", "new1.bin" }, AlignedZip.ReadEntryNames(result));
    }

    [Fact]
    public void Rewrite_ProducesAlignedArchiveThatVerifies()
    {
        var result = AlignedZip.Rewrite(Sample(), NoReplacements,
            [new KeyValuePair<string, byte[]>("extra.bin", Noise(50, 2))]);

        AlignedZip.Verify(result);
        for (int i = 0; i < 4; i++)
        {
            int central = FindCentralHeader(result, i);
            int local = (int)BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(central + 42));
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(local + 26));
            int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(local + 28));
            int dataStart = local + 30 + nameLen + extraLen;
            Assert.Equal(0, dataStart % AlignedZip.Alignment);

            // The central extra records the same data start.
            int cNameLen = BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(central + 28));
            var extra = result.AsSpan(central + 46 + cNameLen);
            Assert.Equal(0x1123, BinaryPrimitives.ReadUInt16LittleEndian(extra));
            Assert.Equal(dataStart, (int)BinaryPrimitives.ReadUInt32LittleEndian(extra[4..]));
        }
    }

    [Fact]
    public void Rewrite_UnchangedEntries_KeepCompressedBytesAndData()
    {
        var source = Sample();
        var aligned = AlignedZip.Rewrite(source, NoReplacements, NoAdditions);
        var changed = AlignedZip.Rewrite(source, new Dictionary<string, byte[]> { ["z.txt"] = Text("other") }, NoAdditions);

        foreach (var name in new[] { "b.txt", "a/first.bin" })
        {
            Assert.Equal(AlignedZip.ReadEntry(source, name), AlignedZip.ReadEntry(changed, name));
            Assert.Equal(CompressedBytes(aligned, name), CompressedBytes(changed, name));
        }
        Assert.Equal(CompressedBytes(source, "b.txt"), CompressedBytes(changed, "b.txt"));
    }

    private static byte[] CompressedBytes(byte[] zip, string name)
    {
        for (int i = 0; ; i++)
        {
            int central = FindCentralHeader(zip, i);
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(central + 28));
            if (Encoding.ASCII.GetString(zip, central + 46, nameLen) != name)
            {
                continue;
            }
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(central + 20));
            int local = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(central + 42));
            int start = local + 30 + BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 26))
                + BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 28));
            return zip.AsSpan(start, size).ToArray();
        }
    }

    [Fact]
    public void Rewrite_ReplacedAndAddedEntries_ReadBackWithValidCrc()
    {
        var replacement = Noise(7000, 3);
        var added = Text(new string('q', 3000));

        var result = AlignedZip.Rewrite(Sample(),
            new Dictionary<string, byte[]> { ["a/first.bin"] = replacement },
            [new KeyValuePair<string, byte[]>("added.txt", added)]);

        AlignedZip.Verify(result);
        Assert.Equal(replacement, AlignedZip.ReadEntry(result, "a/first.bin"));
        Assert.Equal(added, AlignedZip.ReadEntry(result, "added.txt"));
        Assert.Equal(Text("zzz"), AlignedZip.ReadEntry(result, "z.txt"));
    }

    [Fact]
    public void Rewrite_ReplacingStoredEntry_KeepsItStored()
    {
        var source = BuildUnaligned(("s.bin", Noise(300, 9), CompressionLevel.NoCompression));
        var replacement = Noise(400, 10);

        var result = AlignedZip.Rewrite(source, new Dictionary<string, byte[]> { ["s.bin"] = replacement }, NoAdditions);

        Assert.Equal(replacement, AlignedZip.ReadEntry(result, "s.bin"));
        Assert.Equal(replacement, CompressedBytes(result, "s.bin"));
    }

    [Fact]
    public void Rewrite_EmptyReplacementData_IsSupported()
    {
        var result = AlignedZip.Rewrite(Sample(), new Dictionary<string, byte[]> { ["z.txt"] = [] }, NoAdditions);

        AlignedZip.Verify(result);
        Assert.Empty(AlignedZip.ReadEntry(result, "z.txt"));
    }

    [Fact]
    public void Verify_DetectsCorruptedCrc()
    {
        var zip = SampleAligned();
        int central = FindCentralHeader(zip, 1);
        zip[central + 16] ^= 0xFF;

        var ex = Assert.Throws<ZipFormatException>(() => AlignedZip.Verify(zip));
        Assert.Contains("CRC", ex.Message);
        Assert.Throws<ZipFormatException>(() => AlignedZip.ReadEntry(zip, "a/first.bin"));
    }

    [Fact]
    public void Verify_DetectsMisalignedEntry()
    {
        var ex = Assert.Throws<ZipFormatException>(() => AlignedZip.Verify(Sample()));
        Assert.Contains("multiple of", ex.Message);
    }

    [Fact]
    public void Verify_RejectsGarbage()
    {
        Assert.Throws<ZipFormatException>(() => AlignedZip.Verify(Text("not a zip file at all, really not")));
    }

    [Fact]
    public void ReadEntry_MissingEntry_Throws()
    {
        Assert.Throws<ZipFormatException>(() => AlignedZip.ReadEntry(Sample(), "nope.txt"));
    }

    [Fact]
    public void Rewrite_ReplacementOfMissingEntry_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            AlignedZip.Rewrite(Sample(), new Dictionary<string, byte[]> { ["nope"] = [1] }, NoAdditions));
    }

    [Fact]
    public void Rewrite_AdditionThatExistsOrIsDuplicated_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            AlignedZip.Rewrite(Sample(), NoReplacements, [new KeyValuePair<string, byte[]>("z.txt", [1])]));
        Assert.Throws<ArgumentException>(() =>
            AlignedZip.Rewrite(Sample(), NoReplacements,
            [
                new KeyValuePair<string, byte[]>("dup", [1]),
                new KeyValuePair<string, byte[]>("dup", [2]),
            ]));
    }

    [Fact]
    public void Rewrite_NonAsciiAddedName_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            AlignedZip.Rewrite(Sample(), NoReplacements, [new KeyValuePair<string, byte[]>("café", [1])]));
    }

    [Fact]
    public void Rewrite_UnsupportedMethodOnReplacedEntry_Throws()
    {
        var zip = Sample();
        int central = FindCentralHeader(zip, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(zip.AsSpan(central + 10), 12);

        Assert.Throws<ZipFormatException>(() =>
            AlignedZip.Rewrite(zip, new Dictionary<string, byte[]> { ["b.txt"] = [1] }, NoAdditions));
    }

    [Fact]
    public void Parse_RejectsEncryptedEntries_AndDataDescriptors()
    {
        var encrypted = Sample();
        encrypted[FindCentralHeader(encrypted, 0) + 8] |= 0x01;
        Assert.Throws<ZipFormatException>(() => AlignedZip.ReadEntryNames(encrypted));

        var descriptor = Sample();
        descriptor[FindCentralHeader(descriptor, 0) + 8] |= 0x08;
        Assert.Throws<ZipFormatException>(() => AlignedZip.ReadEntryNames(descriptor));
    }

    [Fact]
    public void HasSameLayout_IsTrueOnlyWhileNothingMovesOrIsAdded()
    {
        var original = AlignedZip.Rewrite(Sample(), NoReplacements, NoAdditions);

        var sameSlot = AlignedZip.Rewrite(original, new Dictionary<string, byte[]> { ["b.txt"] = Text(new string('c', 6000)) }, NoAdditions);
        var grown = AlignedZip.Rewrite(original, new Dictionary<string, byte[]> { ["b.txt"] = Noise(9000, 7) }, NoAdditions);
        var added = AlignedZip.Rewrite(original, NoReplacements, [new("new.txt", Text("x"))]);

        Assert.True(AlignedZip.HasSameLayout(original, original));
        Assert.True(AlignedZip.HasSameLayout(original, sameSlot));
        Assert.NotEqual(original, sameSlot);
        Assert.False(AlignedZip.HasSameLayout(original, grown));
        Assert.False(AlignedZip.HasSameLayout(original, added));
    }

    [Fact]
    public void Rewrite_IsIdempotent()
    {
        var once = AlignedZip.Rewrite(Sample(), NoReplacements,
            [new KeyValuePair<string, byte[]>("tail.bin", Noise(5000, 4))]);
        var twice = AlignedZip.Rewrite(once, NoReplacements, NoAdditions);

        Assert.Equal(once, twice);
    }
}
