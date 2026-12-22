namespace MomentumPorter.Porting;

using LibBSP;
using MomentumPorter.Bsp;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;

/// <summary>
/// A text file to write alongside the ported map.
/// </summary>
/// <param name="RelativePath">Path relative to the output BSP's folder, with forward slashes (e.g. "zones/local/kz_x.json")</param>
public sealed record ExtraOutput(string RelativePath, string Content);

/// <param name="mapName">The ported map's name, which map specific files (e.g. its soundscapes) are named after</param>
/// <param name="gameDirectory">The game's folder that the map came from (holding gameinfo.txt), if known</param>
/// <param name="report">Where to count changes and warnings; a job passes its own so every step shares one</param>
public sealed class PortContext(BSP bsp, string mapName, string? gameDirectory, PortReport? report = null)
{
    // Precache table size (MAX_MODELS), shared by brush models and studio models
    private const int MaxModels = 4096;

    private BrushModelEditor? _brushModels;

    public BSP Bsp { get; } = bsp;

    public LibBSP.Entities EntityLump { get; } = bsp.Entities ?? throw new InvalidDataException("BSP has no entity lump");

    // Snapshot, so conversions can add entities while iterating
    public List<Entity> Entities => EntityLump.ToList();

    public BrushModelEditor BrushModels => _brushModels ??= new BrushModelEditor(Bsp);

    public PortReport Report { get; } = report ?? new PortReport();

    public string MapName { get; } = mapName;

    public string? GameDirectory { get; } = gameDirectory;

    /// <summary>
    /// Write a zone file from the map's timer entities, for profiles that can (<see cref="IGameProfile.WritesZones"/>).
    /// Off, the timer entities are left for zoning the map in game.
    /// </summary>
    public bool ConvertZones { get; init; } = true;

    /// <summary>
    /// The output is compressed after the port, so edits to the packed files don't need to keep them compressed.
    /// </summary>
    public bool CompressesOutput { get; init; }

    /// <summary>
    /// Files the conversion produced besides the BSP (e.g. a zone file), written next to the output BSP.
    /// </summary>
    public List<ExtraOutput> ExtraOutputs { get; } = [];

    /// <summary>
    /// The source game's files (its VPKs and loose folders), for conversions that need to look at a model or
    /// material the map uses but doesn't pack. Null when the game isn't available; the caller disposes it.
    /// </summary>
    public Assets.Vpk.GameContent? GameContent { get; set; }

    /// <summary>
    /// Whether a model the map uses has a collision model (a .phy next to its .mdl), looked for in the map's pak file
    /// and then the game's files. Null when the game's files aren't available and the map doesn't pack it, so it
    /// can't be told.
    /// </summary>
    public bool? ModelHasCollision(string modelPath)
    {
        string phy = Path.ChangeExtension(modelPath.Replace('\\', '/'), ".phy");
        if (HasPakFile(phy))
            return true;

        if (GameContent is null)
            return null;

        // The map packs the model itself: it would pack the .phy alongside, so none means none
        if (HasPakFile(modelPath.Replace('\\', '/')))
            return false;

        return GameContent.Exists(phy) ? true : GameContent.Exists(modelPath.Replace('\\', '/')) ? false : null;
    }

    /// <summary>
    /// Whether a file is packed in the map.
    /// </summary>
    public bool HasPakFile(string path)
    {
        if (Bsp.PakFile is not { Data.Length: > 0 } pak)
            return false;

        using ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data));
        return FindEntry(zip, path) is not null;
    }

    /// <summary>
    /// Reads a text file packed in the map, or returns null if it isn't packed.
    /// </summary>
    public string? ReadPakFile(string path)
    {
        if (Bsp.PakFile is not { Data.Length: > 0 } pak)
            return null;

        using ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data));
        ZipArchiveEntry? entry = FindEntry(zip, path);
        if (entry is null)
            return null;

        using var reader = new StreamReader(entry.OpenEntryStream(), Entity.TextEncoding);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Reads a file packed in the map, or returns null if it isn't packed.
    /// </summary>
    public byte[]? ReadPakFileBytes(string path)
    {
        if (Bsp.PakFile is not { Data.Length: > 0 } pak)
            return null;

        using ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data));
        return FindEntry(zip, path) is { } entry ? ReadEntry(entry) : null;
    }

    /// <summary>
    /// The paths of every file packed in the map, with forward slashes.
    /// </summary>
    public IReadOnlyList<string> ListPakFiles()
    {
        if (Bsp.PakFile is not { Data.Length: > 0 } pak)
            return [];

        using ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data));
        return zip.Entries.Where(x => !x.IsDirectory && x.Key is not null).Select(x => x.Key!.Replace('\\', '/')).ToList();
    }

    /// <summary>
    /// Packs a text file into the map, replacing any packed file with the same path.
    /// </summary>
    public void WritePakFile(string path, string text) => WritePakFiles([(path, Entity.TextEncoding.GetBytes(text))]);

    /// <summary>
    /// Packs files into the map in one go, replacing any packed files with the same paths.
    /// </summary>
    public void WritePakFiles(IEnumerable<(string Path, byte[] Data)> files)
    {
        EditPakFiles(zip =>
        {
            foreach ((string path, byte[] data) in files)
            {
                if (FindEntry(zip, path) is { } existing)
                    zip.RemoveEntry(existing);

                zip.AddEntry(path, new MemoryStream(data), closeStream: true);
            }
        });
    }

    /// <summary>
    /// Reads the packed files whose path, with forward slashes, matches.
    /// </summary>
    public List<(string Path, byte[] Data)> ReadPakFiles(Func<string, bool> matches)
    {
        if (Bsp.PakFile is not { Data.Length: > 0 } pak)
            return [];

        using ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data));
        return zip.Entries
            .Where(x => !x.IsDirectory && x.Key is not null)
            .Select(x => (Path: x.Key!.Replace('\\', '/'), Entry: x))
            .Where(x => matches(x.Path))
            .Select(x => (x.Path, ReadEntry(x.Entry)))
            .ToList();
    }

    /// <summary>
    /// Changes the map's packed files in one go (see <see cref="FindEntry"/>, <see cref="ReadEntry"/>). Read an entry's
    /// bytes before removing it. The files stay compressed the way they were, unless <see cref="CompressesOutput"/>.
    /// </summary>
    public void EditPakFiles(Action<ZipArchive> edit)
    {
        PakFile pak = Bsp.PakFile ?? throw new InvalidDataException("BSP has no pak file lump");
        using ZipArchive zip = pak.Data.Length > 0 ? (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data)) : (ZipArchive)ZipArchive.CreateArchive();
        bool compress = !CompressesOutput && zip.Entries.Any(x => x.CompressionType == SharpCompress.Common.CompressionType.LZMA);

        edit(zip);
        pak.SetZipArchive(zip, compress);
    }

    /// <summary>The packed file at a path (matched case-insensitively), or null.</summary>
    public static ZipArchiveEntry? FindEntry(ZipArchive zip, string path)
    {
        return zip.Entries.FirstOrDefault(x => !x.IsDirectory && string.Equals(x.Key?.Replace('\\', '/'), path, StringComparison.OrdinalIgnoreCase));
    }

    public static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using Stream stream = entry.OpenEntryStream();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public IEnumerable<Entity> OfClass(string className)
    {
        return Entities.Where(x => x.ClassName.Equals(className, StringComparison.OrdinalIgnoreCase));
    }

    public void AddEntity(Entity entity)
    {
        EntityLump.Add(entity);
    }

    /// <summary>
    /// Turns a brush entity into one entity per brush, each a copy of the original with its own model.
    /// The original entity keeps the first brush.
    /// </summary>
    public List<Entity> SplitByBrush(Entity entity)
    {
        int model = entity.ModelNumber;
        if (model <= 0)
            return [entity];

        List<int> models = BrushModels.SplitModel(model);
        var entities = new List<Entity> { entity };
        foreach (int newModel in models.Skip(1))
        {
            var copy = new Entity(entity, EntityLump) { Model = $"*{newModel}" };
            AddEntity(copy);
            entities.Add(copy);
        }

        return entities;
    }

    /// <summary>
    /// Replaces every output with what <paramref name="rewrite"/> returns for it.
    /// </summary>
    public void RewriteOutputs(Func<Entity, Entity.EntityConnection, Entity.EntityConnection> rewrite)
    {
        foreach (Entity entity in EntityLump)
        {
            for (int i = 0; i < entity.connections.Count; i++)
                entity.connections[i] = rewrite(entity, entity.connections[i]);
        }
    }

    public void CheckLimits()
    {
        if (_brushModels is null)
            return;

        int studioModels = EntityLump
            .Select(x => x.Model)
            .Where(x => x?.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase) == true)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        if (_brushModels.ModelCount + studioModels > MaxModels)
        {
            Report.Warn(
                $"{_brushModels.ModelCount} brush models and {studioModels} entity models are more than the engine can precache ({MaxModels})"
            );
        }
    }
}
