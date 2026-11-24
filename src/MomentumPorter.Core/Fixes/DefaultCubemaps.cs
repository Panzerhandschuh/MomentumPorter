namespace MomentumPorter.Fixes;

using System.Text.RegularExpressions;
using LibBSP;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Porting;

/// <summary>
/// Maps compiled without running <c>buildcubemaps</c> reflect the placeholder cubemaps vbsp packs: a copy of
/// <c>cubemapdefault</c> for every <c>env_cubemap</c>, made from the skybox, or black when the compiler couldn't read
/// the sky. Source 2013 games show those maps with the default cubemap their engine ships, and Momentum's is much
/// brighter, so their water and other reflections look far shinier than they did. The placeholders are replaced with
/// the Source SDK 2013 default cubemap from Momentum's <c>mount/hl2_dir.vpk</c>.
/// </summary>
public static partial class DefaultCubemaps
{
    /// <summary>The Source SDK 2013 default cubemap's path in <c>mount/hl2_dir.vpk</c>.</summary>
    public const string SdkCubemapPath = "materials/engine/defaultcubemap.vtf";

    public sealed record Result(int Written, int Removed);

    [GeneratedRegex(@"\Amaterials/maps/([^/]+)/(c-?\d+_-?\d+_-?\d+|cubemapdefault)(\.hdr)?\.vtf\z", RegexOptions.IgnoreCase)]
    private static partial Regex CubemapFile();

    // What a material's $envmap names when it reflects the map's cubemaps
    [GeneratedRegex(@"\A(env_cubemap|maps/[^/]+/(c-?\d+_-?\d+_-?\d+|cubemapdefault))\z", RegexOptions.IgnoreCase)]
    private static partial Regex CubemapEnvmap();

    /// <summary>
    /// Whether the map's cubemaps were never built: every packed sample texture is still a copy of its folder's
    /// <c>cubemapdefault</c>, which <c>buildcubemaps</c> replaces with its renders.
    /// </summary>
    public static bool AreUnbuilt(IEnumerable<string> pakFiles, Func<string, byte[]?> read)
    {
        foreach (string path in pakFiles)
        {
            Match match = CubemapFile().Match(path.Replace('\\', '/'));
            if (!match.Success || match.Groups[2].Value.Equals("cubemapdefault", StringComparison.OrdinalIgnoreCase))
                continue;

            string defaultPath = $"materials/maps/{match.Groups[1].Value}/cubemapdefault{match.Groups[3].Value}.vtf";
            if (read(defaultPath) is not { } placeholder || read(path) is not { } sample || !sample.AsSpan().SequenceEqual(placeholder))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a material reflects the map's cubemaps, following <c>patch</c> materials to the one they include.
    /// </summary>
    /// <param name="material">The material's name, as the map's texture data lists it</param>
    /// <param name="readVmt">The text of a <c>materials/...vmt</c> path the way the game loads it, or null</param>
    public static bool ReflectsCubemap(string material, Func<string, string?> readVmt)
    {
        string path = "materials/" + material.Replace('\\', '/').TrimStart('/');
        if (!path.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
            path += ".vmt";

        // Patches can include patches
        for (int depth = 0; depth < 8; depth++)
        {
            if (readVmt(path) is not { } vmt)
                return false;

            KeyValuesNode node;
            try
            {
                node = KeyValuesNode.Parse(vmt);
            }
            catch (FormatException)
            {
                return false;
            }

            if (!node.Key.Equals("patch", StringComparison.OrdinalIgnoreCase))
                return FindEnvmaps(node).Any(x => CubemapEnvmap().IsMatch(x.Replace('\\', '/')));

            foreach (string block in new[] { "replace", "insert" })
            {
                if (node.Find(block) is { IsBlock: true } changes && FindEnvmaps(changes).FirstOrDefault() is { } envmap)
                    return CubemapEnvmap().IsMatch(envmap.Replace('\\', '/'));
            }

            if (node.GetString("include") is not { Length: > 0 } include)
                return false;

            path = include.Replace('\\', '/').TrimStart('/');
        }

        return false;
    }

    /// <summary>
    /// Replaces the map's placeholder cubemaps with the default cubemap, when it's a Source 2013 era map whose
    /// cubemaps weren't built and something in the world reflects them. Returns null when the map doesn't need it.
    /// </summary>
    /// <param name="readGameVmt">A material from the games Momentum mounts, for those the map doesn't pack</param>
    /// <param name="defaultCubemap">The Source SDK 2013 default cubemap (<see cref="SdkCubemapPath"/>)</param>
    public static Result? Apply(PortContext context, Func<string, string?> readGameVmt, byte[] defaultCubemap)
    {
        // Later engines ship their own default cubemap
        if (context.Bsp.MapType is not (MapType.Source17 or MapType.Source18 or MapType.Source19 or MapType.Source20))
            return null;

        IReadOnlyList<string> pakFiles = context.ListPakFiles();
        if (!AreUnbuilt(pakFiles, context.ReadPakFileBytes))
            return null;

        string? ReadVmt(string path) => context.ReadPakFile(path) ?? readGameVmt(path);
        if (context.Bsp.Textures is not { } textures || !textures.Any(x => !string.IsNullOrEmpty(x.Name) && ReflectsCubemap(x.Name, ReadVmt)))
            return null;

        var write = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var remove = new List<string>();
        foreach (string path in pakFiles.Select(x => x.Replace('\\', '/')))
        {
            Match match = CubemapFile().Match(path);
            if (!match.Success)
                continue;

            // HDR loads the .vtf when there's no .hdr.vtf, and the default cubemap is LDR only
            if (match.Groups[3].Success)
                remove.Add(path);
            else
                write.Add(path);
        }

        // The engine looks cubemaps up under the map's current name, which may not be the one it was compiled as
        string folder = $"materials/maps/{context.MapName}/";
        write.Add(folder + "cubemapdefault.vtf");
        if (context.Bsp.Cubemaps is { } samples)
        {
            foreach (Cubemap sample in samples)
                write.Add(folder + $"c{(int)sample.Origin.X}_{(int)sample.Origin.Y}_{(int)sample.Origin.Z}.vtf");
        }

        context.EditPakFiles(zip =>
        {
            foreach (string path in remove.Concat(write))
            {
                if (PortContext.FindEntry(zip, path) is { } existing)
                    zip.RemoveEntry(existing);
            }

            foreach (string path in write)
                zip.AddEntry(path, new MemoryStream(defaultCubemap), closeStream: true);
        });

        context.Report.Change("unbuilt cubemaps replaced with the Source SDK 2013 default cubemap", write.Count);
        return new Result(write.Count, remove.Count);
    }

    private static IEnumerable<string> FindEnvmaps(KeyValuesNode block)
    {
        foreach (KeyValuesNode child in block.Children)
        {
            if (child.IsBlock)
            {
                if (child.Key.Equals("Proxies", StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (string envmap in FindEnvmaps(child))
                    yield return envmap;
            }
            else if (child.Key.Equals("$envmap", StringComparison.OrdinalIgnoreCase) && child.Value is { Length: > 0 } value)
            {
                yield return value;
            }
        }
    }
}
