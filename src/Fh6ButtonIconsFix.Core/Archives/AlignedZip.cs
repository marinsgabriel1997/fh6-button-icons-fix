using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Fh6ButtonIconsFix.Core.Archives;

/// <summary>
/// Reads ZIP archives and rewrites them in the layout the game engine requires: original entry order,
/// valid CRCs, and every entry data block starting on a 4096-byte boundary.
/// </summary>
public static class AlignedZip
{
    public const int Alignment = 4096;

    private const uint LocalSignature = 0x04034B50;
    private const uint CentralSignature = 0x02014B50;
    private const uint EndSignature = 0x06054B50;
    private const uint Zip64LocatorSignature = 0x07064B50;
    private const ushort PaddingHeaderId = 0x1123;
    private const int LocalHeaderSize = 30;
    private const int CentralHeaderSize = 46;
    private const int EndRecordSize = 22;

    private sealed class Entry
    {
        public ushort VersionMadeBy;
        public ushort VersionNeeded;
        public ushort Flags;
        public ushort Method;
        public ushort Time;
        public ushort Date;
        public uint Crc;
        public uint CompressedSize;
        public uint UncompressedSize;
        public byte[] NameBytes = [];
        public ushort InternalAttributes;
        public uint ExternalAttributes;
        public byte[] Comment = [];
        public uint LocalOffset;
        public long DataStart;
        public string Name = "";

        public Entry Copy() => (Entry)MemberwiseClone();
    }

    public static IReadOnlyList<string> ReadEntryNames(byte[] zip)
    {
        return Parse(zip).Select(e => e.Name).ToList();
    }

    public static byte[] ReadEntry(byte[] zip, string name)
    {
        var entry = Parse(zip).FirstOrDefault(e => e.Name == name)
            ?? throw new ZipFormatException($"Entry '{name}' not found.");
        return Extract(zip, entry);
    }

    public static byte[] Rewrite(
        byte[] original,
        IReadOnlyDictionary<string, byte[]> replacements,
        IReadOnlyList<KeyValuePair<string, byte[]>> additions)
    {
        var entries = Parse(original);
        var names = new HashSet<string>(entries.Select(e => e.Name));

        foreach (var name in replacements.Keys)
        {
            if (!names.Contains(name))
            {
                throw new ArgumentException($"Replacement entry '{name}' does not exist in the archive.", nameof(replacements));
            }
        }

        foreach (var (name, _) in additions)
        {
            if (name.Any(c => c > 0x7F))
            {
                throw new ArgumentException($"Added entry name '{name}' is not ASCII.", nameof(additions));
            }
            if (!names.Add(name))
            {
                throw new ArgumentException($"Added entry '{name}' already exists or is duplicated.", nameof(additions));
            }
        }

        // Each output entry: header fields plus the compressed bytes to write.
        var output = new List<(Entry Header, byte[] Compressed)>();
        foreach (var entry in entries)
        {
            if (replacements.TryGetValue(entry.Name, out var data))
            {
                var copy = entry.Copy();
                copy.Crc = Crc32(data);
                copy.UncompressedSize = checked((uint)data.Length);
                var compressed = copy.Method switch
                {
                    8 => DeflateRaw(data),
                    0 => data,
                    _ => throw new ZipFormatException($"Unsupported compression method {copy.Method} in '{entry.Name}'."),
                };
                copy.CompressedSize = checked((uint)compressed.Length);
                output.Add((copy, compressed));
            }
            else
            {
                output.Add((entry, original.AsSpan(checked((int)entry.DataStart), (int)entry.CompressedSize).ToArray()));
            }
        }

        var last = entries.Count > 0 ? entries[^1] : null;
        foreach (var (name, data) in additions)
        {
            var compressed = DeflateRaw(data);
            output.Add((new Entry
            {
                Name = name,
                NameBytes = Encoding.ASCII.GetBytes(name),
                VersionMadeBy = last?.VersionMadeBy ?? 20,
                VersionNeeded = last?.VersionNeeded ?? 20,
                Flags = last?.Flags ?? 0,
                Method = 8,
                Time = last?.Time ?? 0,
                Date = last?.Date ?? 0x21,
                Crc = Crc32(data),
                CompressedSize = checked((uint)compressed.Length),
                UncompressedSize = checked((uint)data.Length),
                InternalAttributes = last?.InternalAttributes ?? 0,
                ExternalAttributes = last?.ExternalAttributes ?? 0,
            }, compressed));
        }

        using var ms = new MemoryStream();
        var dataStarts = new List<long>();
        var offsets = new List<long>();
        foreach (var (header, compressed) in output)
        {
            long offset = ms.Length;
            int padding = (int)(((-(offset + LocalHeaderSize + header.NameBytes.Length)) % Alignment + Alignment) % Alignment);
            if (padding < 4)
            {
                padding += Alignment;
            }

            var local = new byte[LocalHeaderSize];
            BinaryPrimitives.WriteUInt32LittleEndian(local, LocalSignature);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(4), header.VersionNeeded);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(6), header.Flags);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(8), header.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(10), header.Time);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(12), header.Date);
            BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(14), header.Crc);
            BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(18), header.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(22), header.UncompressedSize);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(26), (ushort)header.NameBytes.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(28), (ushort)padding);
            ms.Write(local);
            ms.Write(header.NameBytes);

            var extra = new byte[padding];
            BinaryPrimitives.WriteUInt16LittleEndian(extra, PaddingHeaderId);
            BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), (ushort)(padding - 4));
            ms.Write(extra);

            offsets.Add(offset);
            dataStarts.Add(ms.Length);
            ms.Write(compressed);
        }

        long centralOffset = ms.Length;
        for (int i = 0; i < output.Count; i++)
        {
            var header = output[i].Header;
            var central = new byte[CentralHeaderSize];
            BinaryPrimitives.WriteUInt32LittleEndian(central, CentralSignature);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(4), header.VersionMadeBy);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(6), header.VersionNeeded);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(8), header.Flags);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(10), header.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(12), header.Time);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(14), header.Date);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(16), header.Crc);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(20), header.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(24), header.UncompressedSize);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(28), (ushort)header.NameBytes.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(30), 8);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(32), (ushort)header.Comment.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(34), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(36), header.InternalAttributes);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(38), header.ExternalAttributes);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(42), checked((uint)offsets[i]));
            ms.Write(central);
            ms.Write(header.NameBytes);

            var extra = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(extra, PaddingHeaderId);
            BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), 4);
            BinaryPrimitives.WriteUInt32LittleEndian(extra.AsSpan(4), checked((uint)dataStarts[i]));
            ms.Write(extra);
            ms.Write(header.Comment);
        }

        long centralSize = ms.Length - centralOffset;
        Span<byte> end = stackalloc byte[EndRecordSize];
        end.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(end, EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(end[8..], checked((ushort)output.Count));
        BinaryPrimitives.WriteUInt16LittleEndian(end[10..], checked((ushort)output.Count));
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], checked((uint)centralSize));
        BinaryPrimitives.WriteUInt32LittleEndian(end[16..], checked((uint)centralOffset));
        ms.Write(end);
        return ms.ToArray();
    }

    /// <summary>
    /// True when <paramref name="rewritten"/> has the size of <paramref name="original"/> and the same entries
    /// with their data at the same offsets, so nothing in the archive moved. The game refuses to start when its
    /// UI archive changes size (seen on the Steam build, 2026-12-04).
    /// </summary>
    public static bool HasSameLayout(byte[] original, byte[] rewritten)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(rewritten);
        if (original.Length != rewritten.Length)
            return false;

        var before = Parse(original);
        var after = Parse(rewritten);
        return before.Count == after.Count
            && before.Zip(after).All(pair => pair.First.Name == pair.Second.Name && pair.First.DataStart == pair.Second.DataStart);
    }

    public static void Verify(byte[] zip)
    {
        foreach (var entry in Parse(zip))
        {
            if (entry.DataStart % Alignment != 0)
            {
                throw new ZipFormatException($"Entry '{entry.Name}' data starts at {entry.DataStart}, which is not a multiple of {Alignment}.");
            }
            Extract(zip, entry);
        }
    }

    private static List<Entry> Parse(byte[] zip)
    {
        int eocd = -1;
        int min = Math.Max(0, zip.Length - EndRecordSize - ushort.MaxValue);
        for (int i = zip.Length - EndRecordSize; i >= min; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == EndSignature)
            {
                eocd = i;
                break;
            }
        }
        if (eocd < 0)
        {
            throw new ZipFormatException("End of central directory record not found.");
        }

        if (eocd >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(eocd - 20)) == Zip64LocatorSignature)
        {
            throw new ZipFormatException("ZIP64 archives are not supported.");
        }

        var end = zip.AsSpan(eocd);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
        uint cdSize = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        uint cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        if (count == 0xFFFF || cdSize == 0xFFFFFFFF || cdOffset == 0xFFFFFFFF)
        {
            throw new ZipFormatException("ZIP64 archives are not supported.");
        }
        if ((long)cdOffset + cdSize > eocd)
        {
            throw new ZipFormatException("Central directory lies outside the archive.");
        }

        var entries = new List<Entry>(count);
        long pos = cdOffset;
        for (int i = 0; i < count; i++)
        {
            if (pos + CentralHeaderSize > zip.Length || BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan((int)pos)) != CentralSignature)
            {
                throw new ZipFormatException($"Bad central directory signature for entry {i}.");
            }
            var c = zip.AsSpan((int)pos);
            var e = new Entry
            {
                VersionMadeBy = BinaryPrimitives.ReadUInt16LittleEndian(c[4..]),
                VersionNeeded = BinaryPrimitives.ReadUInt16LittleEndian(c[6..]),
                Flags = BinaryPrimitives.ReadUInt16LittleEndian(c[8..]),
                Method = BinaryPrimitives.ReadUInt16LittleEndian(c[10..]),
                Time = BinaryPrimitives.ReadUInt16LittleEndian(c[12..]),
                Date = BinaryPrimitives.ReadUInt16LittleEndian(c[14..]),
                Crc = BinaryPrimitives.ReadUInt32LittleEndian(c[16..]),
                CompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(c[20..]),
                UncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(c[24..]),
                InternalAttributes = BinaryPrimitives.ReadUInt16LittleEndian(c[36..]),
                ExternalAttributes = BinaryPrimitives.ReadUInt32LittleEndian(c[38..]),
                LocalOffset = BinaryPrimitives.ReadUInt32LittleEndian(c[42..]),
            };
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(c[28..]);
            int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(c[30..]);
            int commentLen = BinaryPrimitives.ReadUInt16LittleEndian(c[32..]);
            long next = pos + CentralHeaderSize + nameLen + extraLen + commentLen;
            if (next > zip.Length)
            {
                throw new ZipFormatException($"Central directory record {i} is truncated.");
            }
            e.NameBytes = c.Slice(CentralHeaderSize, nameLen).ToArray();
            e.Comment = c.Slice(CentralHeaderSize + nameLen + extraLen, commentLen).ToArray();
            e.Name = Encoding.UTF8.GetString(e.NameBytes);

            if ((e.Flags & 1) != 0)
            {
                throw new ZipFormatException($"Entry '{e.Name}' is encrypted, which is not supported.");
            }
            if ((e.Flags & 8) != 0)
            {
                throw new ZipFormatException($"Entry '{e.Name}' uses a data descriptor, which is not supported.");
            }
            if (e.CompressedSize == 0xFFFFFFFF || e.UncompressedSize == 0xFFFFFFFF || e.LocalOffset == 0xFFFFFFFF)
            {
                throw new ZipFormatException("ZIP64 archives are not supported.");
            }

            long lh = e.LocalOffset;
            if (lh + LocalHeaderSize > zip.Length || BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan((int)lh)) != LocalSignature)
            {
                throw new ZipFormatException($"Bad local header signature for entry '{e.Name}'.");
            }
            var l = zip.AsSpan((int)lh);
            e.DataStart = lh + LocalHeaderSize + BinaryPrimitives.ReadUInt16LittleEndian(l[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(l[28..]);
            if (e.DataStart + e.CompressedSize > zip.Length)
            {
                throw new ZipFormatException($"Data of entry '{e.Name}' extends past the end of the archive.");
            }

            entries.Add(e);
            pos = next;
        }
        return entries;
    }

    private static byte[] Extract(byte[] zip, Entry entry)
    {
        byte[] data;
        switch (entry.Method)
        {
            case 0:
                data = zip.AsSpan((int)entry.DataStart, (int)entry.CompressedSize).ToArray();
                break;
            case 8:
                try
                {
                    using var input = new MemoryStream(zip, (int)entry.DataStart, (int)entry.CompressedSize, writable: false);
                    using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                    using var result = new MemoryStream();
                    deflate.CopyTo(result);
                    data = result.ToArray();
                }
                catch (InvalidDataException ex)
                {
                    throw new ZipFormatException($"Entry '{entry.Name}' has invalid compressed data: {ex.Message}");
                }
                break;
            default:
                throw new ZipFormatException($"Unsupported compression method {entry.Method} in '{entry.Name}'.");
        }

        if (data.Length != entry.UncompressedSize)
        {
            throw new ZipFormatException($"Entry '{entry.Name}' has size {data.Length}, expected {entry.UncompressedSize}.");
        }
        if (Crc32(data) != entry.Crc)
        {
            throw new ZipFormatException($"CRC mismatch in entry '{entry.Name}'.");
        }
        return data;
    }

    private static byte[] DeflateRaw(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var deflate = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(data);
        }
        return ms.ToArray();
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFFFFFF;
    }
}
