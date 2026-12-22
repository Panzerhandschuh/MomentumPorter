namespace MomentumPorter.Fixes;

using System.Globalization;
using System.Text.RegularExpressions;
using LibBSP;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Porting;

/// <summary>
/// Multiplies <c>$color2</c> into <c>$selfillumtint</c>. Source 2013's <c>VertexLitGeneric</c> tints the
/// self-illuminated part of a model with <c>$color2</c>, Momentum's only tints the lit part.
/// </summary>
public static partial class SelfIllumTint
{
    // Marks a material as already tinted, so porting a ported map doesn't tint it again; the engine ignores % keys
    private const string TintedKey = "%porter_selfillumtint_scaled";

    [GeneratedRegex(@"\Avertexlitgeneric(_(hdr_)?dx\d+)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex ModelShader();

    /// <summary>
    /// The material's text with <c>$color2</c> multiplied into its self-illumination tint, or null when it doesn't
    /// need it.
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

        if (!ModelShader().IsMatch(material.Key) || !IsOn(material, "$selfillum") || IsOn(material, "$blendtintbybasealpha")
            || material.GetString(TintedKey) is not null || material.GetString("$color2") is not { Length: > 0 } color2)
            return null;

        // A proxy would overwrite the tint, or change $color2 without it
        if (material.Find("Proxies") is { } proxies && Leaves(proxies).Any(x => IsTint(x.Value!)))
            return null;

        float[] color = RefractEnvmaps.ParseColor(color2);
        if (color.All(x => x == 1.0f))
            return null;

        // $color2 is gamma encoded up to 1 and linear above it; $selfillumtint is always linear
        float[] tint = RefractEnvmaps.ParseColor(material.GetString("$selfillumtint") ?? "1");
        IEnumerable<string> tinted = tint.Zip(color, (x, y) => x * (y > 1.0f ? y : MathF.Pow(Math.Max(y, 0.0f), 2.2f)))
            .Select(x => x.ToString("0.####", CultureInfo.InvariantCulture));

        material.Set("$selfillumtint", $"[{string.Join(" ", tinted)}]");
        material.Set(TintedKey, "1");
        return material.Write();
    }

    /// <summary>
    /// Tints the map's packed self-illuminated model materials, when it's a Source 2013 era map. Returns how many were.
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
            context.Report.Change("self-illuminated materials given their $color2 tint, which Momentum only applies to the lit part", fixes.Count);
        }

        return fixes.Count;
    }

    private static bool IsOn(KeyValuesNode material, string key) =>
        float.TryParse(material.GetString(key), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && value != 0.0f;

    private static bool IsTint(string variable) =>
        variable.StartsWith("$color2", StringComparison.OrdinalIgnoreCase) || variable.StartsWith("$selfillumtint", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<KeyValuesNode> Leaves(KeyValuesNode block) => block.Children.SelectMany(x => x.IsBlock ? Leaves(x) : [x]);
}
