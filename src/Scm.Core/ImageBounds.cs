using System.Buffers.Binary;

namespace Scm.Core;
// Cheap dimension validation for common browser-native containers. Reject an unreadable
// dimension header before browser decode. This is not a full codec validator.
public static class ImageBounds
{
    public const long MaxPixels = 64_000_000;
    public const long MaxCompressed = 128L * 1024 * 1024;
    public static void Check(long width, long height)
    {
        if (width <= 0 || height <= 0 || width > MaxPixels / height)
            throw new InvalidDataException("Image exceeds the 64-megapixel limit or has invalid dimensions.");
    }

    static uint U32(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt32BigEndian(b.Slice(i, 4));
    static int L32(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadInt32LittleEndian(b.Slice(i, 4));
    static ushort L16(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(i, 2));
    static ushort B16(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt16BigEndian(b.Slice(i, 2));
    static int L24(ReadOnlySpan<byte> b, int i) => b[i] | b[i + 1] << 8 | b[i + 2] << 16;
    public static void Validate(ReadOnlySpan<byte> b, string extension)
    {
        if (b.Length == 0 || b.Length > MaxCompressed)
            throw new InvalidDataException("Image is empty or exceeds 128 MiB.");
        switch (extension.ToLowerInvariant())
        {
            case ".png":
                if (b.Length >= 24 && b[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) && U32(b, 8) == 13 && b.Slice(12, 4).SequenceEqual("IHDR"u8))
                {
                    Check(U32(b, 16), U32(b, 20));
                    return;
                }

                break;
            case ".gif":
                if (b.Length >= 10 && (b[..6].SequenceEqual("GIF87a"u8) || b[..6].SequenceEqual("GIF89a"u8)))
                {
                    Check(L16(b, 6), L16(b, 8));
                    return;
                }

                break;
            case ".bmp":
                if (b.Length >= 26 && b[..2].SequenceEqual("BM"u8))
                {
                    if (L32(b, 14) == 12)
                    {
                        Check(L16(b, 18), L16(b, 20));
                        return;
                    }

                    if (L32(b, 14) >= 40)
                    {
                        Check(L32(b, 18), Math.Abs((long)L32(b, 22)));
                        return;
                    }
                }

                break;
            case ".jpg":
            case ".jpeg":
                if (b.Length < 4 || b[0] != 255 || b[1] != 216)
                    break;
                for (int p = 2; p + 3 < b.Length;)
                {
                    if (b[p++] != 255)
                        break;
                    while (p < b.Length && b[p] == 255)
                        p++;
                    if (p >= b.Length)
                        break;
                    int marker = b[p++];
                    if (marker is 0xd9 or 0xda)
                        break;
                    if (marker is 0x01 or >= 0xd0 and <= 0xd7)
                        continue;
                    if (p + 2 > b.Length)
                        break;
                    int size = B16(b, p);
                    if (size < 2 || p + size > b.Length)
                        break;
                    if (marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf)
                    {
                        if (size >= 7)
                        {
                            Check(B16(b, p + 5), B16(b, p + 3));
                            return;
                        }

                        break;
                    }

                    p += size;
                }

                break;
            case ".webp":
                if (b.Length < 20 || !b[..4].SequenceEqual("RIFF"u8) || !b.Slice(8, 4).SequenceEqual("WEBP"u8))
                    break;
                for (int p = 12; p + 8 <= b.Length;)
                {
                    int size = L32(b, p + 4), start = p + 8;
                    if (size < 0 || size > b.Length - start)
                        break;
                    var tag = b.Slice(p, 4);
                    var payload = b.Slice(start, size);
                    if (tag.SequenceEqual("VP8X"u8) && size >= 10)
                    {
                        Check(1 + L24(payload, 4), 1 + L24(payload, 7));
                        return;
                    }

                    if (tag.SequenceEqual("VP8L"u8) && size >= 5 && payload[0] == 0x2f)
                    {
                        Check(1 + payload[1] + ((payload[2] & 0x3f) << 8), 1 + (payload[2] >> 6) + (payload[3] << 2) + ((payload[4] & 0xf) << 10));
                        return;
                    }

                    if (tag.SequenceEqual("VP8 "u8) && size >= 10 && payload.Slice(3, 3).SequenceEqual(new byte[] { 0x9d, 0x01, 0x2a }))
                    {
                        Check(L16(payload, 6) & 0x3fff, L16(payload, 8) & 0x3fff);
                        return;
                    }

                    long next = (long)start + size + (size & 1);
                    if (next > b.Length)
                        break;
                    p = (int)next;
                }

                break;
            case ".ico":
                ValidateIcon(b);
                return;
            case ".avif":
                if (AvifProperties(b, 0))
                    return;
                break;
            // TIFF uses the WPF frame dimension check instead of the browser path.
            case ".tif":
            case ".tiff":
                return;
        }

        throw InvalidHeader();
    }

    static InvalidDataException InvalidHeader() => new("Image dimensions are missing or invalid.");
    static void ValidateIcon(ReadOnlySpan<byte> b)
    {
        if (b.Length < 6 || L16(b, 0) != 0 || L16(b, 2) != 1)
            throw InvalidHeader();
        int count = L16(b, 4), directoryEnd = 6 + 16 * count;
        if (count == 0 || directoryEnd > b.Length)
            throw InvalidHeader();
        for (int p = 6; p < directoryEnd; p += 16)
        {
            int size = L32(b, p + 8), offset = L32(b, p + 12);
            if (offset < directoryEnd || size < 12 || size > b.Length - offset)
                throw InvalidHeader();
            var frame = b.Slice(offset, size);
            int header = L32(frame, 0);
            if (header == 12)
            {
                Check(L16(frame, 4), L16(frame, 6) / 2);
            }
            else if (header >= 40 && header <= frame.Length)
            {
                Check(L32(frame, 4), Math.Abs((long)L32(frame, 8)) / 2);
            }
            else
            {
                Validate(frame, ".png");
            }
        }
    }

    // Only descend the ISO BMFF path meta / iprp / ipco / ispe. Metadata
    // and payloads may contain arbitrary text resembling a box identifier.
    static bool AvifProperties(ReadOnlySpan<byte> boxes, int depth)
    {
        bool found = false;
        while (!boxes.IsEmpty)
        {
            if (boxes.Length < 8)
                throw InvalidHeader();
            long size = U32(boxes, 0);
            var tag = boxes.Slice(4, 4);
            int header = 8;
            if (size == 1)
            {
                if (boxes.Length < 16)
                    throw InvalidHeader();
                size = BinaryPrimitives.ReadInt64BigEndian(boxes.Slice(8, 8));
                header = 16;
            }
            else if (size == 0)
                size = boxes.Length;
            if (size < header || size > boxes.Length)
                throw InvalidHeader();
            var body = boxes.Slice(header, (int)size - header);
            if (depth == 0 && tag.SequenceEqual("meta"u8))
            {
                if (body.Length < 4)
                    throw InvalidHeader();
                found |= AvifProperties(body[4..], 1);
            }
            else if ((depth == 1 && tag.SequenceEqual("iprp"u8)) || (depth == 2 && tag.SequenceEqual("ipco"u8)))
            {
                found |= AvifProperties(body, depth + 1);
            }
            else if (depth == 3 && tag.SequenceEqual("ispe"u8))
            {
                if (body.Length < 12)
                    throw InvalidHeader();
                Check(U32(body, 4), U32(body, 8));
                found = true;
            }

            boxes = boxes[(int)size..];
        }

        return found;
    }
}
