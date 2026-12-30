using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Install;

/// <summary>
/// Pairs of ownable locations that an army can walk between, by save id with the lower one first. The save has no adjacency,
/// so land borders come from the pixels of the location map, and straits from the adjacency list. Canals are left out: they have to be built.
/// </summary>
public sealed partial record Eu5MapBorders(IReadOnlySet<(int First, int Second)> Land, IReadOnlySet<(int First, int Second)> Straits)
{
    private const int BytesPerPixel = 3;

    /// <exception cref="Eu5InstallException">A map file is missing or has an unexpected structure.</exception>
    public static Eu5MapBorders Read(Eu5Install install, Eu5MapCatalog map)
    {
        var ids = map.LocationNames.Select((name, index) => (name, Id: index + 1)).ToDictionary(pair => pair.name, pair => pair.Id, StringComparer.Ordinal);
        var ownable = map.Areas.SelectMany(area => area.LocationIds).ToHashSet();
        var land = Parse(install.LocationImagePath, path => ReadImage(path, Parse(install.LocationColorsPath, file => ReadColors(file, ids))));
        var straits = Parse(install.AdjacenciesPath, path => ReadStraits(path, ids));
        return new(land.Where(IsOwnable).ToHashSet(), straits.Where(IsOwnable).ToHashSet());

        bool IsOwnable((int First, int Second) pair) => ownable.Contains(pair.First) && ownable.Contains(pair.Second);
    }

    private static T Parse<T>(string path, Func<string, T> read)
    {
        try { return read(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new Eu5InstallException($"Cannot read the EU5 map file '{path}': {exception.Message}", exception);
        }
    }

    private static Dictionary<int, int> ReadColors(string path, Dictionary<string, int> ids)
    {
        var colors = new Dictionary<int, int>();
        foreach (var match in File.ReadLines(path).Select(line => ColorLine().Match(line)).Where(match => match.Success))
            if (ids.TryGetValue(match.Groups[1].Value, out var id))
                colors[int.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = id;
        return colors.Count == ids.Count ? colors : throw new InvalidDataException($"{colors.Count} of {ids.Count} locations have their own color.");
    }

    private static HashSet<(int, int)> ReadStraits(string path, Dictionary<string, int> ids)
    {
        var straits = new HashSet<(int, int)>();
        foreach (var cells in File.ReadLines(path).Skip(1).Select(line => line.Split(';')).Where(cells => cells is [_, _, "sea", ..]))
            straits.Add(ids.TryGetValue(cells[0], out var from) && ids.TryGetValue(cells[1], out var to)
                ? Pair(from, to) : throw new InvalidDataException($"Unknown location in the strait '{cells[0]}' - '{cells[1]}'."));
        return straits;
    }

    /// <summary>Pairs of colors that touch in a PNG. The decoder covers only the format of the game map: 8-bit RGB without interlacing.</summary>
    private static HashSet<(int, int)> ReadImage(string path, Dictionary<int, int> colors)
    {
        using var file = File.OpenRead(path);
        file.Position = 8;
        using var compressed = new MemoryStream();
        int width = 0, height = 0;
        var chunk = new byte[8];
        string type;
        do
        {
            file.ReadExactly(chunk);
            type = Encoding.ASCII.GetString(chunk, 4, 4);
            var length = BinaryPrimitives.ReadInt32BigEndian(chunk);
            if (length < 0 || length > file.Length)
                throw new InvalidDataException("It is not a PNG image.");
            var data = new byte[length];
            file.ReadExactly(data);
            file.Position += 4;
            if (type == "IHDR")
            {
                (width, height) = (BinaryPrimitives.ReadInt32BigEndian(data), BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4)));
                if (data is not [_, _, _, _, _, _, _, _, 8, 2, _, _, 0])
                    throw new InvalidDataException("Expected an 8-bit RGB PNG without interlacing.");
            }
            else if (type == "IDAT")
                compressed.Write(data);
        } while (type != "IEND");

        compressed.Position = 0;
        using var pixels = new ZLibStream(compressed, CompressionMode.Decompress);
        var pairs = new HashSet<(int, int)>();
        var (row, above) = (new byte[width * BytesPerPixel], new byte[width * BytesPerPixel]);
        var (rowColors, aboveColors) = (new int[width], new int[width]);
        for (var y = 0; y < height; y++)
        {
            var filter = pixels.ReadByte();
            pixels.ReadExactly(row);
            Unfilter(filter, row, above);
            for (var x = 0; x < width; x++)
            {
                var color = row[x * BytesPerPixel] << 16 | row[x * BytesPerPixel + 1] << 8 | row[x * BytesPerPixel + 2];
                rowColors[x] = color;
                if (x > 0 && rowColors[x - 1] != color)
                    pairs.Add(Pair(rowColors[x - 1], color));
                if (y > 0 && aboveColors[x] != color)
                    pairs.Add(Pair(aboveColors[x], color));
            }

            // The map is a cylinder: default.map has wrap_x = yes.
            if (rowColors[0] != rowColors[^1])
                pairs.Add(Pair(rowColors[0], rowColors[^1]));
            (row, above) = (above, row);
            (rowColors, aboveColors) = (aboveColors, rowColors);
        }

        return pairs.Where(pair => colors.ContainsKey(pair.Item1) && colors.ContainsKey(pair.Item2))
            .Select(pair => Pair(colors[pair.Item1], colors[pair.Item2])).ToHashSet();
    }

    private static void Unfilter(int filter, byte[] row, byte[] above)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= BytesPerPixel ? row[i - BytesPerPixel] : 0, up = above[i], corner = i >= BytesPerPixel ? above[i - BytesPerPixel] : 0;
            row[i] += (byte)(filter switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, corner),
                _ => throw new InvalidDataException($"Unknown PNG filter {filter}.")
            });
        }
    }

    private static int Paeth(int left, int up, int corner)
    {
        var (toLeft, toUp, toCorner) = (Math.Abs(up - corner), Math.Abs(left - corner), Math.Abs(left + up - 2 * corner));
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }

    private static (int, int) Pair(int first, int second) => first < second ? (first, second) : (second, first);

    // The game leaves out leading zeros of a color.
    [GeneratedRegex(@"^\s*([^\s=#]+)\s*=\s*([0-9a-fA-F]{1,6})\b")]
    private static partial Regex ColorLine();
}
