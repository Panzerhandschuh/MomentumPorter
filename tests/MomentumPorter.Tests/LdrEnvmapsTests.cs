namespace MomentumPorter.Tests;

using System.Runtime.InteropServices;
using LibBSP;
using MomentumPorter.Fixes;
using MomentumPorter.Porting;
using MomentumPorter.Steam;
using Xunit;

/// <summary>
/// Giving 8-bit cubemaps the 16 times boost Source 2013's integer HDR showed them with.
/// </summary>
public class LdrEnvmapsTests
{
    private const int Rgba16161616F = 24;

    // A 4x4 version 7.2 VTF without mips; cubemaps of that version have a seventh face, the spheremap
    private static byte[] Vtf(int format, byte[] face, bool isCubemap = true, byte[]? bgr888Thumbnail = null)
    {
        var header = new byte[80];
        "VTF\0"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(4), 7);
        BitConverter.TryWriteBytes(header.AsSpan(8), 2);
        BitConverter.TryWriteBytes(header.AsSpan(12), header.Length);
        BitConverter.TryWriteBytes(header.AsSpan(16), (short)4);
        BitConverter.TryWriteBytes(header.AsSpan(18), (short)4);
        BitConverter.TryWriteBytes(header.AsSpan(20), isCubemap ? 0x4300 : 0x300); // no mips or LODs, envmap
        BitConverter.TryWriteBytes(header.AsSpan(24), (short)1);
        BitConverter.TryWriteBytes(header.AsSpan(48), 1.0f);
        BitConverter.TryWriteBytes(header.AsSpan(52), format);
        header[56] = 1;
        BitConverter.TryWriteBytes(header.AsSpan(57), bgr888Thumbnail is null ? -1 : 3);
        header[61] = header[62] = (byte)(bgr888Thumbnail is null ? 0 : 4);
        header[63] = 1;
        return [.. header, .. bgr888Thumbnail ?? [], .. Enumerable.Repeat(face, isCubemap ? 7 : 1).SelectMany(x => x)];
    }

    private static byte[] Bgr888(byte r, byte g, byte b) => Enumerable.Repeat(new[] { b, g, r }, 16).SelectMany(x => x).ToArray();

    // One block with both endpoints pure red
    private static readonly byte[] RedDxt5 = [255, 255, 0, 0, 0, 0, 0, 0, 0x00, 0xF8, 0x00, 0xF8, 0, 0, 0, 0];

    private static void AssertFaces(byte[]? vtf, float r, float g, float b)
    {
        Assert.NotNull(vtf);
        Assert.Equal(Rgba16161616F, BitConverter.ToInt32(vtf, 52));

        ReadOnlySpan<Half> pixels = MemoryMarshal.Cast<byte, Half>(vtf.AsSpan(vtf.Length - (7 * 16 * 8)));
        for (int i = 0; i < pixels.Length; i += 4)
        {
            Assert.Equal(r, (float)pixels[i], 0.01f);
            Assert.Equal(g, (float)pixels[i + 1], 0.01f);
            Assert.Equal(b, (float)pixels[i + 2], 0.01f);
            Assert.Equal(1.0f, (float)pixels[i + 3], 0.01f);
        }
    }

    [Fact]
    public void EightBitCubemapsComeOut16TimesAsBright()
    {
        byte[]? bright = LdrEnvmaps.Brighten(Vtf(3, Bgr888(255, 51, 0)));
        AssertFaces(bright, 16.0f, 3.2f, 0.0f);
        AssertFaces(LdrEnvmaps.Brighten(Vtf(15, RedDxt5)), 16.0f, 0.0f, 0.0f);
        AssertFaces(LdrEnvmaps.Brighten(Vtf(3, Bgr888(255, 51, 0), bgr888Thumbnail: Bgr888(1, 2, 3))), 16.0f, 3.2f, 0.0f);

        // Float cubemaps already show at full brightness
        Assert.Null(LdrEnvmaps.Brighten(bright!));
    }

    [Fact]
    public void OnlyCubemapsAreBrightened()
    {
        Assert.Null(LdrEnvmaps.Brighten(Vtf(3, Bgr888(255, 51, 0), isCubemap: false)));
    }

    [Fact]
    public void EnvmapsAreFoundThroughPatches()
    {
        var vmts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["materials/snow.vmt"] = "LightmappedGeneric { $envmap a/glint }",
            ["materials/maps/a/snow_wvt.vmt"] = "patch { include materials/snow.vmt }",
            ["materials/maps/a/ice.vmt"] = "patch { include materials/glass.vmt insert { $envmap a/ice } }",
            ["materials/glass.vmt"] = "Refract { $normalmap a/n }",
            ["materials/proxy.vmt"] = "LightmappedGeneric { Proxies { $envmap a/glint } }",
        };
        (string, string)? Find(string path) => LdrEnvmaps.FindEnvmap(path, x => vmts.GetValueOrDefault(x));

        Assert.Equal(("LightmappedGeneric", "a/glint"), Find("materials/snow.vmt"));
        Assert.Equal(("LightmappedGeneric", "a/glint"), Find("materials/maps/a/snow_wvt.vmt"));
        Assert.Equal(("Refract", "a/ice"), Find("materials/maps/a/ice.vmt"));
        Assert.Null(Find("materials/glass.vmt"));
        Assert.Null(Find("materials/proxy.vmt"));
        Assert.Null(Find("materials/missing.vmt"));
    }

    [Fact]
    public void SurfStarlightsSnowGlintsLikeCss()
    {
        GameLocation? css = new SteamLocator().Find(KnownGame.CounterStrikeSource);
        if (css?.ContentDirectory is not { } content || Path.Combine(content, "maps", "surf_starlight.bsp") is not { } path || !File.Exists(path))
            return;

        var context = new PortContext(new BSP(new FileInfo(path)), "surf_starlight", null) { CompressesOutput = true };

        Assert.Equal(1, LdrEnvmaps.Apply(context, _ => null));
        Assert.True(context.HasPakFile("materials/starlight/glint_cube.hdr.vtf"));
        Assert.Equal(0, LdrEnvmaps.Apply(context, _ => null));
    }
}
