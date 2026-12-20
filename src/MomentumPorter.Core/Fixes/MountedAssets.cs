namespace MomentumPorter.Fixes;

using System.Text.RegularExpressions;
using LibBSP;
using MomentumPorter.Assets.Vpk;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;
using MomentumPorter.Settings;
using MomentumPorter.Steam;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;

/// <summary>
/// Lumper's "Remove Game Assets" job: files a map packs that Momentum mounts anyway from CS:S, CS:GO, TF2, Portal 2 or
/// HL2 are dead weight (and Valve's to boot), so the submission docs have them removed. A packed file goes when one of
/// them ships the same file at the same path (<see cref="GameAssetList"/>, or the installed games). One that differs is
/// a deliberate replacement and stays, with a warning. Textures packed under another name go too, once the map's
/// materials use the original.
/// </summary>
public static partial class MountedAssets
{
    /// <summary>A game Momentum mounts, with its files open.</summary>
    public sealed record MountedGame(string Name, GameContent Content) : IDisposable
    {
        public void Dispose() => Content.Dispose();
    }

    // Packed folders that are the map's own even when a path matches (cubemaps, the map's scripts)
    private static readonly string[] MapOwnPrefixes = ["materials/maps/", "maps/", "resource/overviews/"];

    private static readonly string[] ModelExtensions = [".dx90.vtx", ".dx80.vtx", ".sw.vtx", ".vtx", ".vvd", ".phy"];

    /// <summary>
    /// Opens the mounted games that are installed; the ones that aren't are logged.
    /// </summary>
    public static List<MountedGame> OpenMountedGames(SteamLocator steam, PorterSettings settings, IPortLog log)
    {
        var games = new List<MountedGame>();
        string? momentum = settings.ResolveMomentumContentDirectory(steam) is { } content
            ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(content))
            : null;

        foreach (SourceGameInfo game in new[] { SourceGames.CounterStrikeSource, SourceGames.CounterStrikeGlobalOffensive, SourceGames.TeamFortress2, SourceGames.HalfLife2 })
        {
            try
            {
                games.Add(new MountedGame(game.Name, SourceGames.Open(game, steam, momentum, settings.ResolveGameContentDirectory(game))));
            }
            catch (DirectoryNotFoundException)
            {
                log.Info($"{game.Name} isn't installed, so a few of the assets the map packs from it, like sounds, may not be recognised");
            }
        }

        string? portal2 = steam.Find(KnownGame.Portal2)?.ContentDirectory;
        string portal2Vpk = portal2 is null ? "" : Path.Combine(portal2, "pak01_dir.vpk");
        if (File.Exists(portal2Vpk))
            games.Add(new MountedGame(KnownGame.Portal2.Name, new GameContent(KnownGame.Portal2.Name, [new VpkReader(portal2Vpk)])));
        else
            log.Info($"{KnownGame.Portal2.Name} isn't installed, so a few of the assets the map packs from it, like sounds, may not be recognised");

        return games;
    }

    /// <summary>
    /// Removes the packed files the mounted games ship too. Returns how many were removed.
    /// </summary>
    /// <param name="games">The installed games, for the files <paramref name="assets"/> doesn't list</param>
    public static int Remove(PortContext context, IReadOnlyList<MountedGame> games, GameAssetList assets, CancellationToken cancellation = default)
    {
        if (context.Bsp.PakFile is not { Data.Length: > 0 } pak)
            return 0;

        // Path -> game
        var removed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<(string Path, string Game)>();
        var renamed = new List<(string Path, IReadOnlyList<GameAsset> Originals)>();
        var packed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var materials = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data)))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(x => !x.IsDirectory && x.Key is not null))
            {
                cancellation.ThrowIfCancellationRequested();
                string path = entry.Key!.Replace('\\', '/');
                byte[] data = PortContext.ReadEntry(entry);
                packed.Add(path);
                if (path.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
                    materials[path] = Entity.TextEncoding.GetString(data);

                if (MapOwnPrefixes.Any(x => path.StartsWith(x, StringComparison.OrdinalIgnoreCase)))
                    continue;

                IReadOnlyList<GameAsset> originals = assets.Find(GameAssetList.Hash(data));
                string? owner = originals.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))?.Game
                    ?? games.FirstOrDefault(x => ReadFromVpks(x, path) is { } mounted && data.AsSpan().SequenceEqual(mounted))?.Name;
                if (owner is not null)
                    removed[path] = owner;
                else if ((assets.FindGame(path) ?? games.FirstOrDefault(x => FindVpk(x, path) is not null)?.Name) is { } other)
                    kept.Add((path, other));
                else if (originals.Count > 0 && path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase))
                    renamed.Add((path, originals));
            }
        }

        // A model the map changed can't use another version of its files
        foreach (string path in removed.Keys.Where(x => ModelName(x) is { } model && packed.Contains(model) && !removed.ContainsKey(model) && assets.HasSeveralVersions(x)).ToList())
        {
            kept.Add((path, removed[path]));
            removed.Remove(path);
        }

        var redirected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int renamedCount = 0;
        foreach ((string path, IReadOnlyList<GameAsset> originals) in renamed)
        {
            // The engine never loads a file for env_cubemap
            if (path.Equals("materials/env_cubemap.vtf", StringComparison.OrdinalIgnoreCase))
            {
                removed[path] = originals[0].Game;
                continue;
            }

            GameAsset? original = originals.FirstOrDefault(x => x.Path.StartsWith("materials/") && x.Path.EndsWith(".vtf") && (!packed.Contains(x.Path) || removed.ContainsKey(x.Path)) && !assets.HasSeveralVersions(x.Path));
            if (original is null || IsHdrPair(path, packed) || IsHdrPair(original.Path, packed) || EntitiesUseTexture(context, path, packed) || RedirectTexture(materials, path, original.Path) is not { } changes)
            {
                context.Report.Warn($"{path} is a renamed copy of {originals[0].Game}'s {originals[0].Path} and was kept, since what uses it couldn't be pointed at the original");
                continue;
            }

            foreach ((string material, string text) in changes)
                redirected[material] = materials[material] = text;
            removed[path] = original.Game;
            renamedCount++;
        }

        if (removed.Count > 0)
        {
            context.EditPakFiles(zip =>
            {
                foreach (ZipArchiveEntry entry in zip.Entries.Where(x => !x.IsDirectory && x.Key is not null).ToList())
                {
                    string path = entry.Key!.Replace('\\', '/');
                    if (removed.ContainsKey(path))
                    {
                        zip.RemoveEntry(entry);
                    }
                    else if (redirected.TryGetValue(path, out string? text))
                    {
                        string key = entry.Key!;
                        zip.RemoveEntry(entry);
                        zip.AddEntry(key, new MemoryStream(Entity.TextEncoding.GetBytes(text)), closeStream: true);
                    }
                }
            });

            foreach (IGrouping<string, string> game in removed.Values.GroupBy(x => x))
                context.Report.Change($"packed files removed that Momentum mounts from {game.Key}", game.Count());
            if (renamedCount > 0)
                context.Report.Change("of them renamed textures, whose materials use the game's own now", renamedCount);
        }

        foreach ((string path, string game) in kept)
            context.Report.Warn($"{path} differs from {game}'s copy and was kept; check that the map means to replace it");

        return removed.Count;
    }

    /// <summary>
    /// The materials that use a texture with it replaced by another, or null if some use of it can't be.
    /// </summary>
    /// <param name="materials">Material path -> text</param>
    public static Dictionary<string, string>? RedirectTexture(IReadOnlyDictionary<string, string> materials, string from, string to)
    {
        string name = TextureName(from);
        string newName = TextureName(to);
        string file = name[(name.LastIndexOf('/') + 1)..];
        var changes = new Dictionary<string, string>();
        foreach ((string path, string vmt) in materials)
        {
            if (!vmt.Contains(file, StringComparison.OrdinalIgnoreCase))
                continue;

            string text = KeyAndValue().Replace(vmt, match =>
            {
                if (NamesMaterial(match.Groups["key"].Value.Trim('"')) || !TextureName(match.Groups["value"].Value.Trim('"')).Equals(name, StringComparison.OrdinalIgnoreCase))
                    return match.Value;

                return $"{match.Groups["key"].Value}{match.Groups["space"].Value}\"{newName}\"";
            });

            try
            {
                if (UsesTexture(KeyValuesNode.ParseDocument(text), name))
                    return null;
            }
            catch (FormatException)
            {
                return null;
            }

            if (text != vmt)
                changes[path] = text;
        }

        return changes;
    }

    private static bool UsesTexture(KeyValuesNode node, string name) => node.Children.Any(x => x.IsBlock
        ? UsesTexture(x, name)
        : !NamesMaterial(x.Key) && TextureName(x.Value!).Equals(name, StringComparison.OrdinalIgnoreCase));

    // include, $bottommaterial, $fallbackmaterial...
    private static bool NamesMaterial(string key) => key.Equals("include", StringComparison.OrdinalIgnoreCase) || key.Contains("material", StringComparison.OrdinalIgnoreCase);

    private static string TextureName(string path)
    {
        string name = path.Replace('\\', '/').Trim('/');
        if (name.StartsWith("materials/", StringComparison.OrdinalIgnoreCase))
            name = name["materials/".Length..];
        return name.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    // HDR loads x.hdr.vtf for x
    private static bool IsHdrPair(string path, HashSet<string> packed) =>
        path.EndsWith(".hdr.vtf", StringComparison.OrdinalIgnoreCase) || packed.Contains(Path.ChangeExtension(path, ".hdr.vtf"));

    // Entities name materials, except an env_projectedtexture. A name that isn't a packed material may be a texture too.
    private static bool EntitiesUseTexture(PortContext context, string path, HashSet<string> packed)
    {
        string name = TextureName(path);
        bool isMaterial = packed.Contains($"materials/{name}.vmt");
        return context.EntityLump.Any(entity =>
            entity.Any(x => (!isMaterial || x.Key.Equals("texturename", StringComparison.OrdinalIgnoreCase)) && TextureName(x.Value).Equals(name, StringComparison.OrdinalIgnoreCase))
            || entity.connections.Any(x => TextureName(x.param ?? "").Equals(name, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The .mdl that a model's other files (.vvd, .dx90.vtx, .phy...) go with, or null for anything else.</summary>
    private static string? ModelName(string path)
    {
        string? extension = ModelExtensions.FirstOrDefault(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase));
        return extension is null ? null : path[..^extension.Length] + ".mdl";
    }

    // The games' download folders are mounted too, but hold whatever the player happened to download
    private static IContentSource? FindVpk(MountedGame game, string path) => game.Content.Sources.FirstOrDefault(x => x is not FolderSource && x.Exists(path));

    private static byte[]? ReadFromVpks(MountedGame game, string path) => FindVpk(game, path)?.Read(path);

    [GeneratedRegex(@"(?<key>(?>""[^""\n]*""|[^\s""{}]+))(?:(?<space>[ \t]*)(?<value>""[^""\n]*""|[^\s""{}]+))?")]
    private static partial Regex KeyAndValue();
}
