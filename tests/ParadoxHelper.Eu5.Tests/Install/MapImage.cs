using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ParadoxHelper.Eu5.Tests.Install;

/// <summary>Writes 8-bit RGB PNG images that use every row filter in turn.</summary>
internal static class MapImage
{
    public static void Write(string path, int[][] rows, byte colorType = 2)
    {
        var width = rows[0].Length;
        using var pixels = new MemoryStream();
        var above = new byte[width * 3];
        for (var y = 0; y < rows.Length; y++)
        {
            var row = rows[y].SelectMany(color => new[] { (byte)(color >> 16), (byte)(color >> 8), (byte)color }).ToArray();
            var filter = y % 5;
            pixels.WriteByte((byte)filter);
            for (var i = 0; i < row.Length; i++)
            {
                int left = i < 3 ? 0 : row[i - 3], up = above[i], corner = i < 3 ? 0 : above[i - 3], estimate = left + up - corner;
                var nearest = new[] { left, up, corner }.MinBy(value => Math.Abs(estimate - value));
                pixels.WriteByte((byte)(row[i] - new[] { 0, left, up, (left + up) / 2, nearest }[filter]));
            }

            above = row;
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, true))
            zlib.Write(pixels.ToArray());
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), rows.Length);
        (header[8], header[9]) = (8, colorType);
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var data = compressed.ToArray();
        foreach (var (type, bytes) in new[] { ("IHDR", header), ("IDAT", data[..(data.Length / 2)]), ("IDAT", data[(data.Length / 2)..]), ("IEND", []) })
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            file.Write(length);
            file.Write(Encoding.ASCII.GetBytes(type));
            file.Write(bytes);
            file.Write(new byte[4]); // The reader does not check the CRC.
        }
    }
}
