// Builds src/MomentumPorter.Core/Assets/Vpk/game-assets.bin, the list of files the games Momentum mounts ship, from
// Lumper's asset manifest. Run it when Lumper updates the manifest:
//   dotnet run tools/build-game-assets.cs -- ../lumper/resources/AssetManifest.rsv
using System.IO.Compression;
using System.Text;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: dotnet run tools/build-game-assets.cs -- <AssetManifest.rsv> [output]");
    return 1;
}

string output = args.Length > 1 ? args[1] : Path.Combine("src", "MomentumPorter.Core", "Assets", "Vpk", "game-assets.bin");

// Lumper's origins -> the porter's game ids (SourceGames), and Portal 2, which the porter has no id for
var origins = new Dictionary<string, string>
{
    ["css"] = "css",
    ["csgo"] = "csgo",
    ["tf2"] = "tf2",
    ["hl2"] = "hl2",
    ["hl2e1"] = "hl2",
    ["hl2e2"] = "hl2",
    ["portal2"] = "portal2",
};
string[] games = [.. origins.Values.Distinct()];

// Rows end in FD and fields in FF: VPK, path, length, SHA-1, CRC32. Outside a VPK ("."), the path starts with the origin.
var assets = new SortedSet<(string Path, int Game, string Hash)>(Comparer<(string Path, int Game, string Hash)>.Create((a, b) =>
    string.CompareOrdinal(a.Path, b.Path) is not 0 and var path ? path
    : a.Game != b.Game ? a.Game.CompareTo(b.Game)
    : string.CompareOrdinal(a.Hash, b.Hash)));
byte[] manifest = File.ReadAllBytes(args[0]);
for (int start = 0; start < manifest.Length;)
{
    int length = manifest.AsSpan(start).IndexOf((byte)0xFD);
    byte[] row = manifest[start..(length < 0 ? manifest.Length : start + length)];
    start += row.Length + 1;

    var fields = new List<string>();
    for (int field = 0; field < row.Length;)
    {
        int end = Array.IndexOf(row, (byte)0xFF, field);
        if (end < 0)
            end = row.Length;
        fields.Add(Encoding.UTF8.GetString(row, field, end - field));
        field = end + 1;
    }

    if (fields.Count < 4)
        continue;

    string assetPath = fields[1].ToLowerInvariant();
    string vpk = fields[0];
    string origin = vpk;
    if (vpk.Contains('/'))
        origin = vpk[..vpk.IndexOf('/')];
    else if (assetPath.Contains('/'))
        (origin, assetPath) = (assetPath[..assetPath.IndexOf('/')], assetPath[(assetPath.IndexOf('/') + 1)..]);

    if (origins.TryGetValue(origin, out string? game))
        assets.Add((assetPath, Array.IndexOf(games, game), fields[3].ToUpperInvariant()));
}

using (var writer = new BinaryWriter(new BrotliStream(File.Create(output), CompressionLevel.SmallestSize)))
{
    writer.Write(string.Join('\n', games));
    writer.Write(assets.Count);
    foreach (var asset in assets)
        writer.Write((byte)asset.Game);
    writer.Write(string.Join('\n', assets.Select(x => x.Path)));
    // The first 8 bytes of each SHA-1
    foreach (var asset in assets)
        writer.Write(Convert.FromHexString(asset.Hash), 0, 8);
}

Console.WriteLine($"{assets.Count:N0} files from {string.Join(", ", games)}: {new FileInfo(output).Length / 1024.0 / 1024.0:0.0} MB");
return 0;
