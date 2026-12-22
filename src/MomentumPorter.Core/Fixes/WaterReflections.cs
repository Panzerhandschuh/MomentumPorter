namespace MomentumPorter.Fixes;

using System.Buffers.Binary;
using LibBSP;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Porting;

/// <summary>
/// Sets <c>$reflect2dskybox</c> on water materials. Source 2013 always reflects the 2D skybox in water, Momentum
/// reflects black without the key.
/// </summary>
public static class WaterReflections
{
    private const string SkyKey = "$reflect2dskybox";

    private const int LeafWaterDataLump = 36;

    private const int LeafWaterDataSize = 12;

    /// <summary>
    /// The water material's text with the sky in its reflections, or null when it doesn't need it.
    /// </summary>
    /// <param name="readVmt">Reads the material a patch includes, or null if it isn't packed</param>
    public static string? Fix(string vmt, Func<string, string?> readVmt)
    {
        if (Parse(vmt) is not { } material)
            return null;

        KeyValuesNode? source = material;
        for (int depth = 0; source is not null && depth < 8; depth++)
        {
            if (Leaves(source).Any(x => x.Key.Equals(SkyKey, StringComparison.OrdinalIgnoreCase)))
                return null;

            if (!IsPatch(source))
            {
                if (!Leaves(source).Any(x => x.Key.Equals("$reflecttexture", StringComparison.OrdinalIgnoreCase)))
                    return null;

                break;
            }

            source = source.GetString("include") is { } include && readVmt(include.Replace('\\', '/')) is { } included ? Parse(included) : null;
        }

        (IsPatch(material) ? material.GetOrAddBlock("insert") : material).Set(SkyKey, "1");
        return material.Write();
    }

    /// <summary>
    /// Makes the map's packed water materials reflect the sky, when it's a Source 2013 era map. Returns how many were
    /// changed.
    /// </summary>
    public static int Apply(PortContext context)
    {
        if (context.Bsp.MapType is not (MapType.Source17 or MapType.Source18 or MapType.Source19 or MapType.Source20))
            return 0;

        var fixes = new List<(string Path, byte[] Data)>();
        foreach (string name in FindWaterMaterials(context.Bsp).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string path = $"materials/{name.Replace('\\', '/').TrimStart('/')}.vmt";
            if (context.ReadPakFile(path) is { } vmt && Fix(vmt, context.ReadPakFile) is { } text)
                fixes.Add((path, Entity.TextEncoding.GetBytes(text)));
        }

        if (fixes.Count > 0)
        {
            context.WritePakFiles(fixes);
            context.Report.Change("water materials set to reflect the sky, which Momentum leaves out by default", fixes.Count);
        }

        return fixes.Count;
    }

    // The engine takes a water volume's reflection settings from the material in its leaf water data
    private static IEnumerable<string> FindWaterMaterials(BSP bsp)
    {
        byte[] water = bsp.Reader.ReadLump(bsp[LeafWaterDataLump]);
        for (int offset = 0; offset + LeafWaterDataSize <= water.Length; offset += LeafWaterDataSize)
        {
            int info = BinaryPrimitives.ReadInt16LittleEndian(water.AsSpan(offset + 8));
            if (info < 0 || info >= bsp.TextureInfo.Count)
                continue;

            TextureData data = bsp.TextureData[bsp.TextureInfo[info].TextureIndex];
            yield return bsp.Textures.GetTextureAtOffset((uint)bsp.TextureTable[data.TextureStringOffsetIndex]);
        }
    }

    private static KeyValuesNode? Parse(string vmt)
    {
        try
        {
            return KeyValuesNode.Parse(vmt);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool IsPatch(KeyValuesNode material) => material.Key.Equals("patch", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<KeyValuesNode> Leaves(KeyValuesNode block) => block.Children.SelectMany(x => x.IsBlock ? Leaves(x) : [x]);
}
