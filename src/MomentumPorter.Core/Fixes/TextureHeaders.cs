namespace MomentumPorter.Fixes;

using System.Buffers.Binary;
using MomentumPorter.Porting;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;

/// <summary>
/// Lowers the resource count of VTFs that claim more than their header has room for. CS:S loads them, but Momentum
/// shows the error texture.
/// </summary>
public static class TextureHeaders
{
    private const int MinorVersionOffset = 8;
    private const int HeaderSizeOffset = 12;
    private const int ResourceCountOffset = 68;
    private const int ResourcesOffset = 80;
    private const int ResourceSize = 8;

    /// <summary>
    /// The resource count a VTF should have, or null when its own is fine.
    /// </summary>
    /// <param name="header">At least the file's first 80 bytes, if it has that many</param>
    public static int? FindResourceCount(ReadOnlySpan<byte> header)
    {
        // Resources came with version 7.3
        if (header.Length < ResourcesOffset || !header.StartsWith("VTF\0"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[MinorVersionOffset..]) < 3)
            return null;

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(header[HeaderSizeOffset..]);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(header[ResourceCountOffset..]);
        if (headerSize < ResourcesOffset + ResourceSize)
            return null;

        uint room = (headerSize - ResourcesOffset) / ResourceSize;
        return count > room ? (int)room : null;
    }

    /// <summary>
    /// Fixes the resource count of the map's packed textures. Returns how many were wrong.
    /// </summary>
    public static int Apply(PortContext context)
    {
        if (context.Bsp.PakFile is not { Data.Length: > 0 } pak)
            return 0;

        var fixes = new List<(string Path, byte[] Data)>();
        using (ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data)))
        {
            var header = new byte[ResourcesOffset];
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.IsDirectory || entry.Key is not { } path || !path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase))
                    continue;

                int read;
                using (Stream stream = entry.OpenEntryStream())
                    read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);

                if (FindResourceCount(header.AsSpan(0, read)) is not { } count)
                    continue;

                byte[] file = PortContext.ReadEntry(entry);
                BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(ResourceCountOffset), count);
                fixes.Add((path.Replace('\\', '/'), file));
            }
        }

        if (fixes.Count > 0)
        {
            context.WritePakFiles(fixes);
            context.Report.Change("textures whose header claimed more resources than it holds, which Momentum shows as the error texture", fixes.Count);
        }

        return fixes.Count;
    }
}
