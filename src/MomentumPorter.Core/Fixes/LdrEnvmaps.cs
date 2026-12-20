namespace MomentumPorter.Fixes;

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using LibBSP;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Porting;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using sourcepp.vtfpp;

/// <summary>
/// The other side of <see cref="RefractEnvmaps"/>: integer HDR multiplies every cubemap sample by 16, including those
/// of 8-bit cubemaps without a <c>.hdr.vtf</c>, and Momentum's float HDR doesn't. Such cubemaps get a <c>.hdr.vtf</c>
/// with the boost baked in, which HDR loads first.
/// </summary>
public static partial class LdrEnvmaps
{
    private const float Scale = 16.0f;

    private const int LightingHdrLump = 53;
    private const int WorldLightsHdrLump = 54;
    private const int LeafAmbientLightingHdrLump = 55;

    // The shaders that apply the boost to a linear sample. Refract, Core and ShatteredGlass don't scale, and Water
    // samples as sRGB.
    [GeneratedRegex(@"\A(lightmappedgeneric|lightmapped_4wayblend|worldvertextransition|vertexlitgeneric|unlitgeneric|windowimposter)(_(hdr_)?dx\d+)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex ScaledShader();

    /// <summary>
    /// The shader and the <c>$envmap</c> a material draws with, following <c>patch</c> materials to the one they
    /// include. Null when it has no envmap or can't be read.
    /// </summary>
    /// <param name="path">The material's <c>materials/...vmt</c> path</param>
    /// <param name="readVmt">The text of such a path the way the game loads it, or null</param>
    public static (string Shader, string Envmap)? FindEnvmap(string path, Func<string, string?> readVmt)
    {
        string? envmap = null;

        // Patches can include patches
        for (int depth = 0; depth < 8; depth++)
        {
            if (readVmt(path) is not { } vmt)
                return null;

            KeyValuesNode material;
            try
            {
                material = KeyValuesNode.Parse(vmt);
            }
            catch (FormatException)
            {
                return null;
            }

            envmap ??= FindValue(material, "$envmap");
            if (!material.Key.Equals("patch", StringComparison.OrdinalIgnoreCase))
                return envmap is null ? null : (material.Key, envmap);

            if (material.GetString("include") is not { Length: > 0 } include)
                return null;

            path = include.Replace('\\', '/').TrimStart('/');
        }

        return null;
    }

    /// <summary>
    /// An 8-bit cubemap as a float one that's 16 times as bright, or null when the file isn't an 8-bit cubemap.
    /// </summary>
    public static byte[]? Brighten(byte[] file)
    {
        using var vtf = new VTF(file);
        if (!vtf || !vtf.HasImageData || vtf.GetFaceCount() <= 1 || !IsLowRange(vtf.GetFormat()))
            return null;

        var images = new List<(byte Mip, ushort Frame, byte Face, byte[] Pixels)>();
        for (byte mip = 0; mip < vtf.GetMipCount(); mip++)
        {
            for (ushort frame = 0; frame < vtf.GetFrameCount(); frame++)
            {
                for (byte face = 0; face < vtf.GetFaceCount(); face++)
                    images.Add((mip, frame, face, ScalePixels(vtf.GetImageDataAsRGBA8888(mip, frame, face))));
            }
        }

        vtf.SetFormat(ImageFormat.RGBA16161616F);
        foreach ((byte mip, ushort frame, byte face, byte[] pixels) in images)
        {
            if (!vtf.SetImage(pixels, ImageFormat.RGBA16161616F, vtf.Width(mip), vtf.Height(mip), mip: mip, frame: frame, face: face))
                return null;
        }

        return vtf.Bake();
    }

    /// <summary>
    /// Packs a float copy of every 8-bit cubemap that the map's packed and world materials reflect by name. Returns
    /// how many were.
    /// </summary>
    /// <param name="readGameFile">A file from the games Momentum mounts, for those the map doesn't pack</param>
    public static int Apply(PortContext context, Func<string, byte[]?> readGameFile)
    {
        // Without HDR lighting the games sample cubemaps the way Momentum does
        if (!HasHdrLighting(context.Bsp) || context.Bsp.PakFile is not { Data.Length: > 0 } pak)
            return 0;

        var packed = new List<(string Path, byte[] Data)>();
        using (ZipArchive zip = (ZipArchive)ZipArchive.OpenArchive(new MemoryStream(pak.Data)))
        {
            Dictionary<string, ZipArchiveEntry> entries = zip.Entries
                .Where(x => !x.IsDirectory && x.Key is not null)
                .GroupBy(x => x.Key!.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

            byte[]? Read(string path) => entries.TryGetValue(path, out ZipArchiveEntry? entry) ? PortContext.ReadEntry(entry) : readGameFile(path);
            string? ReadVmt(string path) => Read(path) is { } bytes ? Entity.TextEncoding.GetString(bytes) : null;

            IEnumerable<string> materials = entries.Keys
                .Where(x => x.StartsWith("materials/", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase));
            if (context.Bsp.Textures is { } textures)
                materials = materials.Concat(textures.Select(x => x.Name).Where(x => !string.IsNullOrEmpty(x)).Select(x => $"materials/{x.Replace('\\', '/').TrimStart('/')}.vmt"));

            // Cubemap -> whether every shader reflecting it applies the boost
            var cubemaps = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (string material in materials.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (FindEnvmap(material, ReadVmt) is not var (shader, envmap))
                    continue;

                string cubemap = envmap.Replace('\\', '/').Trim('/');
                if (cubemap.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase))
                    cubemap = cubemap[..^4];

                // The map's own cubemaps are buildcubemaps' and DefaultCubemaps' business
                if (cubemap.Equals("env_cubemap", StringComparison.OrdinalIgnoreCase) || cubemap.StartsWith("maps/", StringComparison.OrdinalIgnoreCase))
                    continue;

                cubemaps[cubemap] = cubemaps.GetValueOrDefault(cubemap, true) && ScaledShader().IsMatch(shader);
            }

            foreach (string cubemap in cubemaps.Where(x => x.Value).Select(x => x.Key))
            {
                string hdrPath = $"materials/{cubemap}.hdr.vtf";
                if (Read(hdrPath) is not null || Read($"materials/{cubemap}.vtf") is not { } file)
                    continue;

                try
                {
                    if (Brighten(file) is { } bright)
                        packed.Add((hdrPath, bright));
                }
                catch (SEHException)
                {
                    context.Report.Warn($"materials/{cubemap}.vtf couldn't be read, so its reflections may be dimmer than in the original game");
                }
            }
        }

        if (packed.Count == 0)
            return 0;

        context.EditPakFiles(zip =>
        {
            foreach ((string path, byte[] data) in packed)
                zip.AddEntry(path, new MemoryStream(data), closeStream: true);
        });
        context.Report.Change("8-bit cubemaps given an HDR copy 16 times as bright to match Source 2013's integer HDR", packed.Count);

        return packed.Count;
    }

    // What the engine checks before it turns HDR on for a map (CMapLoadHelper::CheckForHDR)
    private static bool HasHdrLighting(BSP bsp) =>
        bsp[LightingHdrLump].length > 0 && bsp[WorldLightsHdrLump].length > 0
        && (bsp.MapType is MapType.Source17 or MapType.Source18 or MapType.Source19 || bsp[LeafAmbientLightingHdrLump].length > 0);

    // Every format the engine had before the float ones holds 0 to 1
    private static bool IsLowRange(ImageFormat format) => format is < ImageFormat.UV88 or ImageFormat.STRATA_BC7;

    private static byte[] ScalePixels(byte[] rgba)
    {
        var scaled = new Half[rgba.Length];
        for (int i = 0; i < rgba.Length; i++)
            scaled[i] = (Half)(rgba[i] / 255.0f * (i % 4 == 3 ? 1.0f : Scale));

        return MemoryMarshal.AsBytes<Half>(scaled).ToArray();
    }

    private static string? FindValue(KeyValuesNode block, string key)
    {
        foreach (KeyValuesNode child in block.Children)
        {
            if (child.IsBlock)
            {
                if (!child.Key.Equals("Proxies", StringComparison.OrdinalIgnoreCase) && FindValue(child, key) is { } nested)
                    return nested;
            }
            else if (child.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && child.Value is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }
}
