namespace MomentumPorter.Tests;

using MomentumPorter.Fixes;
using Xunit;

/// <summary>
/// Telling unbuilt cubemaps from built ones, and which materials reflect them.
/// </summary>
public class DefaultCubemapsTests
{
    private static Func<string, byte[]?> Files(Dictionary<string, byte[]> files) =>
        path => files.TryGetValue(path, out byte[]? data) ? data : null;

    [Fact]
    public void CubemapsAreUnbuiltWhileEverySampleIsAPlaceholder()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["materials/maps/jump_a/cubemapdefault.vtf"] = [1, 2],
            ["materials/maps/jump_a/cubemapdefault.hdr.vtf"] = [3, 4],
            ["materials/maps/jump_a/c0_0_0.vtf"] = [1, 2],
            ["materials/maps/jump_a/c-64_128_-8.hdr.vtf"] = [3, 4],
            ["materials/water/water.vmt"] = [9],
        };
        Assert.True(DefaultCubemaps.AreUnbuilt(files.Keys, Files(files)));

        // buildcubemaps renders every sample
        files["materials/maps/jump_a/c-64_128_-8.hdr.vtf"] = [5, 6];
        Assert.False(DefaultCubemaps.AreUnbuilt(files.Keys, Files(files)));

        files.Remove("materials/maps/jump_a/cubemapdefault.hdr.vtf");
        Assert.False(DefaultCubemaps.AreUnbuilt(files.Keys, Files(files)));

        Assert.True(DefaultCubemaps.AreUnbuilt(["materials/maps/jump_a/cubemapdefault.vtf"], Files(files)));
        Assert.True(DefaultCubemaps.AreUnbuilt([], Files(files)));
    }

    [Fact]
    public void MaterialsReflectingEnvCubemapOrAMapCubemapCount()
    {
        var vmts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["materials/water/water_island_cheap.vmt"] = "Water { $envmap env_cubemap $normalmap water/n }",
            ["materials/water/fallback.vmt"] = "Water { Water_DX81 { $envmap env_cubemap } }",
            ["materials/maps/jump_a/brick_1_2_3.vmt"] = "patch { include materials/brick.vmt insert { $envmap maps/jump_a/c1_2_3 } }",
            ["materials/maps/jump_a/water/water_depth_64.vmt"] = "patch { include materials/water/water_island_cheap.vmt insert { $waterdepth 64 } }",
            ["materials/brick.vmt"] = "LightmappedGeneric { $basetexture brick }",
            ["materials/glass.vmt"] = "LightmappedGeneric { $envmap maps/jump_a/glass_cube }",
            ["materials/proxy.vmt"] = "LightmappedGeneric { Proxies { $envmap env_cubemap } }",
        };
        string? Read(string path) => vmts.TryGetValue(path, out string? text) ? text : null;

        Assert.True(DefaultCubemaps.ReflectsCubemap("WATER/WATER_ISLAND_CHEAP", Read));
        Assert.True(DefaultCubemaps.ReflectsCubemap("water/fallback.vmt", Read));
        Assert.True(DefaultCubemaps.ReflectsCubemap("maps/jump_a/brick_1_2_3", Read));
        Assert.True(DefaultCubemaps.ReflectsCubemap("maps\\jump_a\\water\\water_depth_64", Read));
        Assert.False(DefaultCubemaps.ReflectsCubemap("brick", Read));
        Assert.False(DefaultCubemaps.ReflectsCubemap("glass", Read));
        Assert.False(DefaultCubemaps.ReflectsCubemap("proxy", Read));
        Assert.False(DefaultCubemaps.ReflectsCubemap("missing", Read));
    }
}
