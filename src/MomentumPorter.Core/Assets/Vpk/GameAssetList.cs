namespace MomentumPorter.Assets.Vpk;

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;

/// <summary>A file a game ships.</summary>
/// <param name="Game">The game's name, e.g. Counter-Strike: Source</param>
/// <param name="Path">Its game path, in lower case</param>
public sealed record GameAsset(string Game, string Path);

/// <summary>
/// Hashes of the files the games Momentum mounts ship. HL2's are the original files', most of whose textures and
/// materials differ from Momentum's copy. Built by <c>tools/build-game-assets.cs</c>. Has no HL2 or TF2 sounds and no
/// <c>materials/tools</c>.
/// </summary>
public sealed class GameAssetList
{
    private const string ResourceName = "MomentumPorter.Assets.Vpk.game-assets.bin";

    private static readonly Lazy<GameAssetList> LazyBundled = new(Load);

    private readonly Dictionary<ulong, List<GameAsset>> _byHash = [];
    private readonly Dictionary<string, List<(string Game, ulong Hash)>> _byPath = new(StringComparer.OrdinalIgnoreCase);

    public GameAssetList(IEnumerable<(GameAsset Asset, ulong Hash)> assets)
    {
        foreach ((GameAsset asset, ulong hash) in assets)
        {
            if (!_byHash.TryGetValue(hash, out List<GameAsset>? sameHash))
                _byHash[hash] = sameHash = [];
            sameHash.Add(asset);

            if (!_byPath.TryGetValue(asset.Path, out List<(string, ulong)>? samePath))
                _byPath[asset.Path] = samePath = [];
            samePath.Add((asset.Game, hash));
        }
    }

    /// <summary>The list that comes with the porter.</summary>
    public static GameAssetList Bundled => LazyBundled.Value;

    /// <summary>The start of a file's SHA-1, which the list tells files apart by.</summary>
    public static ulong Hash(ReadOnlySpan<byte> file) => BinaryPrimitives.ReadUInt64BigEndian(SHA1.HashData(file));

    /// <summary>The games' files with these contents.</summary>
    public IReadOnlyList<GameAsset> Find(ulong hash) => _byHash.TryGetValue(hash, out List<GameAsset>? assets) ? assets : [];

    /// <summary>The first game that ships a file at the path, or null.</summary>
    public string? FindGame(string path) => _byPath.TryGetValue(path, out List<(string Game, ulong Hash)>? versions) ? versions[0].Game : null;

    /// <summary>Whether the games that ship a file at the path don't all ship the same one.</summary>
    public bool HasSeveralVersions(string path) => _byPath.TryGetValue(path, out List<(string Game, ulong Hash)>? versions) && versions.Any(x => x.Hash != versions[0].Hash);

    private static GameAssetList Load()
    {
        using Stream stream = typeof(GameAssetList).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is missing from the assembly");
        using var reader = new BinaryReader(new BrotliStream(stream, CompressionMode.Decompress));

        string[] games = reader.ReadString().Split('\n').Select(x => SourceGames.Find(x)?.Name ?? Steam.KnownGame.Portal2.Name).ToArray();
        int count = reader.ReadInt32();
        byte[] owners = reader.ReadBytes(count);
        string[] paths = reader.ReadString().Split('\n');
        byte[] hashes = reader.ReadBytes(count * sizeof(ulong));
        return new GameAssetList(Enumerable.Range(0, count)
            .Select(i => (new GameAsset(games[owners[i]], paths[i]), BinaryPrimitives.ReadUInt64BigEndian(hashes.AsSpan(i * sizeof(ulong))))));
    }
}
