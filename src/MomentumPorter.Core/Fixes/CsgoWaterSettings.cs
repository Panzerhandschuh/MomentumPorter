namespace MomentumPorter.Fixes;

using System.Text.RegularExpressions;
using LibBSP;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Porting;

/// <summary>
/// Removes the settings from <c>Water</c> materials that CS:GO's shader added. Source 2013 ignores them, Momentum
/// applies them.
/// </summary>
public static partial class CsgoWaterSettings
{
    private static readonly string[] Keys = ["$lightmapwaterfog", "$flowmap", "$simpleoverlay"];

    [GeneratedRegex(@"\Awater(_dx90|_dx9_hdr)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex WaterShader();

    /// <summary>
    /// The water material's text without the settings, or null when it has none.
    /// </summary>
    public static string? Fix(string vmt)
    {
        KeyValuesNode material;
        try
        {
            material = KeyValuesNode.Parse(vmt);
        }
        catch (FormatException)
        {
            return null;
        }

        return WaterShader().IsMatch(material.Key) && Remove(material) ? material.Write() : null;
    }

    /// <summary>
    /// Removes the settings from the map's packed water materials, when it's a Source 2013 era map. Returns how many
    /// had any.
    /// </summary>
    public static int Apply(PortContext context)
    {
        if (context.Bsp.MapType is not (MapType.Source17 or MapType.Source18 or MapType.Source19 or MapType.Source20))
            return 0;

        List<(string Path, byte[] Data)> fixes = context.ReadPakFiles(x => x.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
            .Select(x => (x.Path, Text: Fix(Entity.TextEncoding.GetString(x.Data))))
            .Where(x => x.Text is not null)
            .Select(x => (x.Path, Entity.TextEncoding.GetBytes(x.Text!)))
            .ToList();

        if (fixes.Count > 0)
        {
            context.WritePakFiles(fixes);
            context.Report.Change("water materials without their CS:GO-only settings, which Source 2013 games ignore", fixes.Count);
        }

        return fixes.Count;
    }

    private static bool Remove(KeyValuesNode block)
    {
        bool removed = false;
        foreach (string key in Keys)
            removed |= block.Remove(key);

        foreach (KeyValuesNode child in block.Children)
            removed |= Remove(child);

        return removed;
    }
}
