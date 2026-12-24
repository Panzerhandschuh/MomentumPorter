namespace MomentumPorter.Tests;

using BSPConvert.Lib.GoldSrc;
using LibBSP;
using MomentumPorter.Assets.Vpk;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.Fixes;
using MomentumPorter.Games.CounterStrikeSource;
using MomentumPorter.Games.Gokz;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;
using MomentumPorter.Review;
using MomentumPorter.Steam;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// The fixes Lumper's entity review and the entity tools would otherwise ask for by hand. The entity rules run on
/// hand-made entities (the GoldSrc ones through BSPConvert's entity conversion); the rest hosts them in an installed
/// CS:S map, or uses installed maps, and does nothing when those aren't there.
/// </summary>
public class FixesTests(ITestOutputHelper output)
{
    private static Entity Make(string className, params (string Key, string Value)[] keys)
    {
        var entity = new Entity(className);
        foreach ((string key, string value) in keys)
            entity[key] = value;
        return entity;
    }

    private static string? FindCssMap(string name)
    {
        GameLocation? css = new SteamLocator().Find(KnownGame.CounterStrikeSource);
        string? path = css?.ContentDirectory is { } content ? Path.Combine(content, "maps", name + ".bsp") : null;
        return path is not null && File.Exists(path) ? path : null;
    }

    [Fact]
    public void DeadEntitiesAreTheOnesLumperDeniesForDoingNothing()
    {
        List<Entity> entities =
        [
            Make("trigger_changelevel", ("map", "de_dust2")),
            Make("point_servercommand", ("targetname", "cmd")),
            Make("func_buyzone", ("model", "*1")),
            Make("info_map_parameters"),
            Make("trigger_push", ("model", "*2")),
            Make("env_surface_teleport", ("model", "*3")),
            Make("weapon_knife"),
        ];

        List<Entity> dead = DeadEntities.Find(entities);

        // Entities that need replacing (env_surface_teleport) or a decision (weapons) aren't dead
        Assert.Equal(["trigger_changelevel", "point_servercommand", "func_buyzone", "info_map_parameters"], dead.Select(x => x.ClassName));
        Assert.All(dead, x => Assert.False(string.IsNullOrEmpty(DeadEntities.Rules[x.ClassName].Reason)));
        (List<Entity> denied, List<Entity> unknown) = DeadEntities.Sort(entities);
        Assert.Equal(["trigger_changelevel", "point_servercommand"], denied.Select(x => x.ClassName));
        Assert.Equal(["func_buyzone", "info_map_parameters"], unknown.Select(x => x.ClassName));
    }

    [Fact]
    public void GlobalStatesKeepTheOnesALogicAutoReads()
    {
        List<Entity> entities =
        [
            Make("env_global", ("targetname", "a_on"), ("globalstate", "a")),
            Make("env_global", ("targetname", "b_on"), ("globalstate", "b")),
            Make("logic_auto", ("globalstate", "B")),
            Make("logic_branch", ("targetname", "__goldsrc_global_a")),
        ];

        (List<Entity> removable, List<Entity> kept) = GlobalStates.Sort(entities);

        Assert.Equal(["a_on"], removable.Select(x => x.Name));
        Assert.Equal(["b_on"], kept.Select(x => x.Name));
    }

    [Fact]
    public void FixesRunOnAHostedMap()
    {
        if (FindCssMap("de_dust") is not { } path)
            return;

        var bsp = new BSP(new FileInfo(path));
        var context = new PortContext(bsp, "de_dust", null);
        int before = context.Entities.Count;
        Entity dead = Make("trigger_changelevel", ("map", "x"));
        Entity global = Make("env_global", ("targetname", "g"), ("globalstate", "s"));
        Entity keptGlobal = Make("env_global", ("targetname", "k"), ("globalstate", "read"));
        Entity auto = Make("logic_auto", ("globalstate", "read"));
        Entity gravity = Make("trigger_gravity", ("model", "*1"), ("gravity", "0.5"));
        Entity decided = Make("trigger_gravity", ("model", "*2"), ("gravity", "0.5"), ("persist", "0"));
        Entity command = Make("point_servercommand", ("targetname", "server"));
        Entity spawn = Make("logic_auto");
        spawn.connections.Add(new Entity.EntityConnection { name = "OnMapSpawn", target = "server", action = "Command", param = "sv_maxvelocity 3500", delay = 0, fireOnce = -1 });
        foreach (Entity entity in new[] { dead, global, keptGlobal, auto, gravity, decided, command, spawn })
            bsp.Entities.Add(entity);

        // de_dust has the stock CS entities a port drops
        int counterStrike = DeadEntities.Find(context.Entities).Count(x => x.ClassName is "func_buyzone" or "func_bomb_target" or "info_map_parameters");
        Assert.True(counterStrike > 0, "de_dust should have buy zones and bomb targets");

        int removed = DeadEntities.Remove(context) + GlobalStates.Remove(context);
        int persisted = GravityPersistence.Apply(context);

        Assert.Equal(counterStrike + 3, removed);
        Assert.Equal(1, persisted);
        Assert.DoesNotContain(dead, context.Entities);
        Assert.DoesNotContain(command, context.Entities);
        Assert.Contains(spawn, context.Entities);
        Assert.DoesNotContain(global, context.Entities);
        Assert.Contains(keptGlobal, context.Entities);
        Assert.Equal("1", gravity["persist"]);
        Assert.True(EntityTools.IsTagged(gravity));
        Assert.Equal("0", decided["persist"]);
        Assert.False(EntityTools.IsTagged(decided));
        Assert.Equal(before + 8 - removed, context.Entities.Count);

        using var writer = new StringWriter();
        context.Report.Print(writer);
        string report = writer.ToString();
        output.WriteLine(report);
        Assert.Contains("func_buyzone removed", report);
        Assert.Contains("point_servercommand removed", report);
        Assert.Contains("the map ran \"sv_maxvelocity 3500\" through a point_servercommand", report);
        Assert.Contains("env_global removed", report);
        Assert.Contains("env_global \"read\" kept", report);
        Assert.Contains("trigger_gravity set to persist", report);

        // The review now sees the gravity triggers as done and nothing invalid left
        EntityReview review = EntityReview.Analyze(context);
        Assert.Equal(0, review.Items.Single(x => x.Tool == "Invalid entities").Found);
        Assert.Equal(0, review.Items.Single(x => x.Tool == "Unknown entities").Found);
        Assert.Equal(1, review.Items.Single(x => x.Tool == "env_global").Pending);
        Assert.Equal(0, review.Items.Single(x => x.Tool == "Gravity Triggers").Pending);
    }

    [Fact]
    public void OnlyGamesThatKeptGravityGetPersist()
    {
        // Default interface members are reached through the interface
        Assert.True(((IGameProfile)new CounterStrikeSourceProfile()).GravityPersists);
        Assert.True(GameProfiles.Find("kzmod")!.GravityPersists);
        Assert.False(((IGameProfile)new GokzProfile()).GravityPersists);
    }

    [Fact]
    public void RemovesTheEnvGlobalsBspConvertLeavesBehind()
    {
        // A GoldSrc door locked by a multisource that reads a global state, which a button sets through an env_global
        // (as in kz_cg_venice). BSPConvert gives the state a logic_branch the multisource listens to and leaves the
        // env_globals, which only Half-Life's level transitions read
        List<Entity> entities =
        [
            Make("worldspawn"),
            Make("env_global", ("globalstate", "gate"), ("initialstate", "0"), ("spawnflags", "1")),
            Make("env_global", ("targetname", "open_gate"), ("globalstate", "gate"), ("triggermode", "1")),
            Make("multisource", ("targetname", "gate_master"), ("globalstate", "gate")),
            Make("func_door", ("targetname", "gate_door"), ("master", "gate_master"), ("model", "*1")),
            Make("func_button", ("target", "open_gate"), ("model", "*2")),
        ];
        ConvertWithBspConvert(entities);

        var bsp = new BSP("gs_globals", MapType.Source20) { Entities = new Entities() };
        foreach (Entity entity in entities)
            bsp.Entities.Add(entity);
        var context = new PortContext(bsp, "gs_globals", null);
        Assert.Equal(2, context.OfClass("env_global").Count());
        Assert.Contains(context.OfClass("logic_branch"), x => x.Name == "__goldsrc_global_gate");
        Assert.True(EntityReview.Analyze(context).HasMissingRequiredFixes);
        int branches = context.OfClass("logic_branch").Count();

        Assert.Equal(2, GlobalStates.Remove(context));

        Assert.Empty(context.OfClass("env_global"));
        Assert.Equal(branches, context.OfClass("logic_branch").Count());
        EntityReview after = EntityReview.Analyze(context);
        Assert.False(after.HasMissingRequiredFixes, string.Join(Environment.NewLine, after.Lines()));
    }

    // BSPConvert's GoldSrc entity conversion as it runs on a map's entities, dropping the ones Source has no use for
    private static void ConvertWithBspConvert(List<Entity> entities)
    {
        var converter = new GoldSrcEntityConverter(new NoBspConvertLog(), _ => true);
        converter.ConvertTargets(entities, _ => false);
        entities.RemoveAll(x => !converter.Convert(x));
    }

    private sealed class NoBspConvertLog : BSPConvert.Lib.ILogger
    {
        public void Log(string message)
        {
        }
    }

    [Fact]
    public void RemovesPackedFilesMomentumMountsUnlessTheyDiffer()
    {
        if (FindCssMap("bhop_arcane_v1") is not { } path)
            return;

        var steam = new SteamLocator();
        GameContent css;
        try
        {
            css = SourceGames.Open(SourceGames.CounterStrikeSource, steam);
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        using (css)
        {
            // A stock CS:S material packed as is, one the map changed, and one of its own
            string stock = css.List("materials/concrete/").First(x => x.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase));
            byte[] stockBytes = css.Read(stock)!;
            byte[] changed = (byte[])stockBytes.Clone();
            changed[^1] ^= 0xFF;
            string modified = css.List("materials/concrete/").Skip(1).First(x => x.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase));

            var bsp = new BSP(new FileInfo(path));
            var context = new PortContext(bsp, "bhop_arcane_v1", null);
            context.EditPakFiles(zip =>
            {
                zip.AddEntry(stock, new MemoryStream(stockBytes), closeStream: true);
                zip.AddEntry(modified, new MemoryStream(changed), closeStream: true);
                zip.AddEntry("materials/bhop_arcane_v1/own.vmt", new MemoryStream("\"LightmappedGeneric\" {}"u8.ToArray()), closeStream: true);
            });
            int packed = context.ListPakFiles().Count;

            var games = new List<MountedAssets.MountedGame> { new(SourceGames.CounterStrikeSource.Name, css) };
            int removed = MountedAssets.Remove(context, games, GameAssetList.Bundled);

            Assert.Equal(1, removed);
            Assert.False(context.HasPakFile(stock));
            Assert.True(context.HasPakFile(modified));
            Assert.True(context.HasPakFile("materials/bhop_arcane_v1/own.vmt"));
            Assert.Equal(packed - 1, context.ListPakFiles().Count);

            using var writer = new StringWriter();
            context.Report.Print(writer);
            Assert.Contains("packed files removed that Momentum mounts from Counter-Strike: Source", writer.ToString());
            Assert.Contains($"{modified} differs from Counter-Strike: Source's copy and was kept", writer.ToString());
        }
    }

    [Fact]
    public void SkyMaterialsWithoutHdrTexturesSwitchToSkySdr()
    {
        const string vale2 = "\"sky\"\n{\n    \"$basetexture\" \"skybox/sky27bk\"\n    \"$nofog\" \"1\"\n}\n";
        Assert.Equal("\"Sky_SDR\"\n{\n    \"$basetexture\" \"skybox/sky27bk\"\n    \"$nofog\" \"1\"\n}\n", SkyMaterials.Fix(vale2));
        Assert.Equal("// sky\r\n\"Sky_SDR\" { $basetexture skybox/a }", SkyMaterials.Fix("// sky\r\nSky_HDR_DX9 { $basetexture skybox/a }"));

        // Momentum draws these fine: HDR textures to sample, or a shader other than Sky
        Assert.Null(SkyMaterials.Fix("sky { $basetexture skybox/a $hdrcompressedtexture skybox/a_hdr }"));
        Assert.Null(SkyMaterials.Fix("\"sky\" { \"$hdrbasetexture\" \"skybox/a_hdr\" \"$basetexture\" \"skybox/a\" }"));
        Assert.Null(SkyMaterials.Fix("\"UnlitGeneric\" { \"$basetexture\" \"skybox/a\" }"));
        Assert.Null(SkyMaterials.Fix("\"Sky_SDR\" { \"$basetexture\" \"skybox/a\" }"));
    }

    [Fact]
    public void SurfVale2sSkyDrawsWithoutHdrTextures()
    {
        if (FindCssMap("surf_vale2") is not { } path)
            return;

        var context = new PortContext(new BSP(new FileInfo(path)), "surf_vale2", null);

        Assert.Equal(6, SkyMaterials.Apply(context));
        foreach (string side in new[] { "bk", "dn", "ft", "lf", "rt", "up" })
            Assert.StartsWith("\"Sky_SDR\"", context.ReadPakFile($"materials/skybox/sky27{side}.vmt"));
        Assert.Equal(0, SkyMaterials.Apply(context));
    }

    [Fact]
    public void RefractEnvmapTintIsDividedBy16()
    {
        // Above 1 the tint is linear and can stay linear; at or below 1 it's gamma encoded
        Assert.Equal("[1.25 1.25 1.25]", RefractEnvmaps.ScaleTint("[20 20 20]"));
        Assert.Equal("[0.8076 0.8076 0.8076]", RefractEnvmaps.ScaleTint("[10 10 10]"));
        Assert.Equal("[0.2836 0.2836 0.2836]", RefractEnvmaps.ScaleTint("1"));
        Assert.Equal("[0.2836 0.2836 0.2836]", RefractEnvmaps.ScaleTint("{255 255 255}"));

        static bool Float(string envmap) => envmap != "maps/a/ldr";

        string? fixedVmt = RefractEnvmaps.Fix("\"Refract\" { \"$envmap\" \"env_cubemap\" \"$envmaptint\" \"[10 10 10]\" }", Float);
        Assert.Contains("\"$envmaptint\"\t\"[0.8076 0.8076 0.8076]\"", fixedVmt);
        Assert.Null(RefractEnvmaps.Fix(fixedVmt!, Float));

        // No tint means 1; a fallback block's own tint is scaled too
        fixedVmt = RefractEnvmaps.Fix("Refract_DX90 { $envmap env_cubemap Refract_DX90 { $envmaptint \"[2 2 2]\" } }", Float);
        Assert.Contains("\"$envmaptint\"\t\"[0.2836 0.2836 0.2836]\"", fixedVmt);
        Assert.Contains("\"$envmaptint\"\t\"[0.3886 0.3886 0.3886]\"", fixedVmt);

        // Integer HDR left these alone: no envmap, an 8-bit cubemap, or another shader
        Assert.Null(RefractEnvmaps.Fix("Refract { $envmaptint \"[10 10 10]\" }", Float));
        Assert.Null(RefractEnvmaps.Fix("Refract { $envmap maps/a/ldr $envmaptint \"[10 10 10]\" }", Float));
        Assert.Null(RefractEnvmaps.Fix("VertexLitGeneric { $envmap env_cubemap $envmaptint \"[10 10 10]\" }", Float));
    }

    [Fact]
    public void SurfSurrealsIslandWaterReflectsLikeCss()
    {
        if (FindCssMap("surf_surreal") is not { } path)
            return;

        var context = new PortContext(new BSP(new FileInfo(path)), "surf_surreal", null);

        Assert.Equal(2, RefractEnvmaps.Apply(context));
        Assert.Contains("[0.8076 0.8076 0.8076]", context.ReadPakFile("materials/surreal/fakewater2.vmt"));
        Assert.Contains("[0.2836 0.2836 0.2836]", context.ReadPakFile("materials/models/surreal/blobgroup/surreal/fakewater2.vmt"));
        Assert.Equal(0, RefractEnvmaps.Apply(context));
    }

    [Fact]
    public void TextureResourceCountsAreLimitedToTheHeader()
    {
        static byte[] Header(int minorVersion, int headerSize, int resources)
        {
            var header = new byte[80];
            "VTF\0"u8.CopyTo(header);
            BitConverter.TryWriteBytes(header.AsSpan(4), 7);
            BitConverter.TryWriteBytes(header.AsSpan(8), minorVersion);
            BitConverter.TryWriteBytes(header.AsSpan(12), headerSize);
            BitConverter.TryWriteBytes(header.AsSpan(68), resources);
            return header;
        }

        Assert.Equal(2, TextureHeaders.FindResourceCount(Header(4, 96, 3)));
        Assert.Equal(1, TextureHeaders.FindResourceCount(Header(3, 88, -1)));
        Assert.Null(TextureHeaders.FindResourceCount(Header(4, 96, 2)));
        Assert.Null(TextureHeaders.FindResourceCount(Header(5, 104, 2)));

        // Before 7.3 those bytes are padding; without room for a single resource there's no image to keep
        Assert.Null(TextureHeaders.FindResourceCount(Header(2, 80, 3)));
        Assert.Null(TextureHeaders.FindResourceCount(Header(4, 80, 3)));
        Assert.Null(TextureHeaders.FindResourceCount("VTF\0"u8));
        Assert.Null(TextureHeaders.FindResourceCount(new byte[80]));
    }

    [Fact]
    public void SelfIlluminationIsTintedWithColor2()
    {
        string? fixedVmt = SelfIllumTint.Fix("\"vertexlitgeneric\" { \"$color2\" \"{115 150 250}\" \"$selfillum\" \"1\" }");
        Assert.Contains("\"$selfillumtint\"\t\"[0.1734 0.3112 0.9574]\"", fixedVmt);
        Assert.Contains("\"$color2\"\t\"{115 150 250}\"", fixedVmt);
        Assert.Null(SelfIllumTint.Fix(fixedVmt!));

        // The material's own tint is kept, and $color2 above 1 is linear
        fixedVmt = SelfIllumTint.Fix("VertexLitGeneric { $selfillum 1 $selfillumtint \"[2 2 1]\" $color2 \"[3 1 0]\" }");
        Assert.Contains("\"$selfillumtint\"\t\"[6 2 0]\"", fixedVmt);

        Assert.Null(SelfIllumTint.Fix("VertexLitGeneric { $selfillum 0 $color2 \"[1 0 0]\" }"));
        Assert.Null(SelfIllumTint.Fix("VertexLitGeneric { $selfillum 1 $color2 \"[1 1 1]\" }"));
        Assert.Null(SelfIllumTint.Fix("VertexLitGeneric { $selfillum 1 }"));
        Assert.Null(SelfIllumTint.Fix("UnlitGeneric { $selfillum 1 $color2 \"[1 0 0]\" }"));
        Assert.Null(SelfIllumTint.Fix("VertexLitGeneric { $selfillum 1 $blendtintbybasealpha 1 $color2 \"[1 0 0]\" }"));
        Assert.Null(SelfIllumTint.Fix("VertexLitGeneric { $selfillum 1 $color2 \"[1 0 0]\" Proxies { Sine { resultVar $selfillumtint } } }"));
    }

    [Fact]
    public void WaterReflectsTheSky()
    {
        const string water = "Water { $reflecttexture _rt_WaterReflection }";
        string? fixedVmt = WaterReflections.Fix(water, _ => null);
        Assert.Contains("\"$reflect2dskybox\"\t\"1\"", fixedVmt);
        Assert.Null(WaterReflections.Fix(fixedVmt!, _ => null));

        const string patch = "patch { include \"materials\\water.vmt\" replace { $envmap a } }";
        string? fixedPatch = WaterReflections.Fix(patch, x => x == "materials/water.vmt" ? water : null);
        KeyValuesNode material = KeyValuesNode.Parse(fixedPatch!);
        Assert.Equal("1", material.Find("insert")!.GetString("$reflect2dskybox"));
        Assert.Equal("a", material.Find("replace")!.GetString("$envmap"));
        Assert.Null(WaterReflections.Fix(fixedPatch!, _ => water));

        // The game's own materials aren't packed
        Assert.NotNull(WaterReflections.Fix(patch, _ => null));

        Assert.Null(WaterReflections.Fix("Water { $refracttexture _rt_WaterRefraction }", _ => null));
        Assert.Null(WaterReflections.Fix(patch, _ => "Water { $reflecttexture _rt_WaterReflection $reflect2dskybox 0 }"));
    }

    [Fact]
    public void CsgoWaterSettingsAreRemoved()
    {
        string? fixedVmt = CsgoWaterSettings.Fix("Water { $LightmapWaterFog 1 $fogend 900 $flowmap a \"GPU<2\" { $simpleoverlay b $fogstart 0 } }");
        KeyValuesNode material = KeyValuesNode.Parse(fixedVmt!);
        Assert.Equal(["$fogend", "GPU<2"], material.Children.Select(x => x.Key));
        Assert.Equal(["$fogstart"], material.Find("GPU<2")!.Children.Select(x => x.Key));
        Assert.Null(CsgoWaterSettings.Fix(fixedVmt!));

        Assert.NotNull(CsgoWaterSettings.Fix("Water_DX90 { $flowmap a }"));
        Assert.Null(CsgoWaterSettings.Fix("Water { $fogend 900 }"));
        Assert.Null(CsgoWaterSettings.Fix("LightmappedGeneric { $flowmap a }"));
    }

    [Fact]
    public void SurfStarlightsWaterDrawsLikeCss()
    {
        if (FindCssMap("surf_starlight") is not { } path)
            return;

        var context = new PortContext(new BSP(new FileInfo(path)), "surf_starlight", null) { CompressesOutput = true };

        Assert.Equal(2, CsgoWaterSettings.Apply(context));
        string water = context.ReadPakFile("materials/starlight/water_candle.vmt")!;
        Assert.DoesNotContain("$lightmapwaterfog", water);
        Assert.Contains("\"$fogend\"\t\"900\"", water);
        Assert.Equal(0, CsgoWaterSettings.Apply(context));
    }

    [Fact]
    public void SurfSummitsLeavesAndCrystalsDrawLikeCss()
    {
        if (FindCssMap("surf_summit") is not { } path)
            return;

        var context = new PortContext(new BSP(new FileInfo(path)), "surf_summit", null);
        const string leaves = "materials/models/foliage/leaves01_orange.vtf";
        byte[] original = context.ReadPakFileBytes(leaves)!;
        int packed = context.ListPakFiles().Count;

        Assert.Equal(1, TextureHeaders.Apply(context));
        byte[] repaired = context.ReadPakFileBytes(leaves)!;
        Assert.Equal(2, BitConverter.ToInt32(repaired, 68));
        Assert.Equal(original.AsSpan(72), repaired.AsSpan(72));
        Assert.Equal(0, TextureHeaders.Apply(context));

        Assert.Equal(6, SelfIllumTint.Apply(context));
        Assert.Contains("[0.1734 0.3112 0.9574]", context.ReadPakFile("materials/propper/surf_summit/alpine_crystal_08_azure.vmt"));
        Assert.Equal(0, SelfIllumTint.Apply(context));

        Assert.Equal(3, WaterReflections.Apply(context));
        Assert.Contains("$reflect2dskybox", context.ReadPakFile("materials/maps/surf_summit/surf_summit/water_summit_-12128_-6944_13088.vmt"));
        Assert.Equal(0, WaterReflections.Apply(context));
        Assert.Equal(packed, context.ListPakFiles().Count);
    }

    [Fact]
    public async Task ThePortJobRunsTheFixes()
    {
        if (FindCssMap("bhop_monster_jam") is not { } input)
            return;

        using var temp = new TempFolder();
        string outputPath = temp.Combine("bhop_monster_jam.bsp");
        (PortJob job, Steps.MapPortState state) = PortJobFactory.CreateSourceMapJob(input, outputPath, new Options.MapPortOptions { Pack = false, Install = false });
        var context = new PortJobContext { Log = NullLog.Instance, WorkDirectory = temp.Path };
        context.Set(state);

        PortJobResult result = await job.RunAsync(context);

        Assert.True(result.Succeeded, result.Error);
        var ported = new BSP(new FileInfo(outputPath));
        List<Entity> gravity = ported.Entities.Where(x => x.ClassName == "trigger_gravity").ToList();
        Assert.Equal(3, gravity.Count);
        Assert.All(gravity, x => Assert.Equal("1", x["persist"]));
        Assert.DoesNotContain(ported.Entities, x => x.ClassName is "func_buyzone" or "info_map_parameters" or "trigger_changelevel");
        Assert.Equal(0, context.Get<EntityReview>().Items.Single(x => x.Tool == "Gravity Triggers").Pending);
    }
}
