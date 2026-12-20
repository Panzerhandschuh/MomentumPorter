namespace MomentumPorter.Tests;

using System.Text;
using LibBSP;
using MomentumPorter.Assets.Vpk;
using MomentumPorter.Fixes;
using MomentumPorter.Porting;
using Xunit;

/// <summary>
/// Taking files of the games Momentum mounts out of a map, on hand-made maps and games.
/// </summary>
public class MountedAssetsTests
{
    private const string Css = "Counter-Strike: Source";
    private const string CsGo = "Counter-Strike: Global Offensive";

    private static PortContext Map(params (string Path, string Data)[] files)
    {
        var bsp = new BSP("surf_test", MapType.Source20) { Entities = new Entities() };
        bsp.PakFile = new PakFile([], bsp);
        var context = new PortContext(bsp, "surf_test", null) { CompressesOutput = true };
        context.EditPakFiles(zip =>
        {
            foreach ((string path, string data) in files)
                zip.AddEntry(path, new MemoryStream(Encoding.ASCII.GetBytes(data)), closeStream: true);
        });
        return context;
    }

    private static GameAssetList Assets(params (string Game, string Path, string Data)[] assets) =>
        new(assets.Select(x => (new GameAsset(x.Game, x.Path), GameAssetList.Hash(Encoding.ASCII.GetBytes(x.Data)))));

    private static string Report(PortContext context)
    {
        using var writer = new StringWriter();
        context.Report.Print(writer);
        return writer.ToString();
    }

    [Fact]
    public void FilesOfGamesThatAreNotInstalledAreRemoved()
    {
        PortContext map = Map(("materials/Metal/wall.vtf", "css wall"), ("materials/metal/floor.vtf", "my floor"), ("materials/surf_test/own.vtf", "own"), ("materials/maps/surf_test/c0_0_0.vtf", "css wall"));
        GameAssetList assets = Assets((Css, "materials/metal/wall.vtf", "css wall"), (Css, "materials/metal/floor.vtf", "css floor"));

        Assert.Equal(1, MountedAssets.Remove(map, [], assets));
        Assert.Equal(["materials/metal/floor.vtf", "materials/surf_test/own.vtf", "materials/maps/surf_test/c0_0_0.vtf"], map.ListPakFiles());
        Assert.Contains($"materials/metal/floor.vtf differs from {Css}'s copy and was kept", Report(map));
    }

    [Fact]
    public void FilesMatchingAnyGamesVersionAreRemoved()
    {
        PortContext map = Map(("materials/metal/wall.vtf", "csgo wall"));
        GameAssetList assets = Assets((Css, "materials/metal/wall.vtf", "css wall"), (CsGo, "materials/metal/wall.vtf", "csgo wall"));

        Assert.Equal(1, MountedAssets.Remove(map, [], assets));
        Assert.Contains(CsGo, Report(map));
    }

    [Fact]
    public void OnlyTheGamesOwnFilesCountNotDownloadedOnes()
    {
        using var temp = new TempFolder();
        string downloaded = temp.Combine("download", "materials", "surf_test", "own.vtf");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        File.WriteAllText(downloaded, "own");
        PortContext map = Map(("materials/surf_test/own.vtf", "own"));

        using var css = new MountedAssets.MountedGame(Css, new GameContent(Css, [new FolderSource(temp.Combine("download"))]));
        Assert.Equal(0, MountedAssets.Remove(map, [css], Assets()));
        Assert.True(map.HasPakFile("materials/surf_test/own.vtf"));
    }

    [Fact]
    public void MaterialsOfRenamedTexturesUseTheOriginal()
    {
        PortContext map = Map(
            ("materials/surf_test/water_n.vtf", "tf water"),
            ("materials/surf_test/water.vmt", "\"Water\"\n{\n\t\"$normalmap\" \"surf_test\\water_n\" // keep\n\t$bottommaterial surf_test/water_n\n\t\"Water_DX60\" { \"$bumpmap\" \"Surf_Test/water_n.vtf\" }\n}\n"),
            ("materials/surf_test/other.vmt", "\"Water\" { \"$normalmap\" \"surf_test/water_n2\" }"));

        Assert.Equal(1, MountedAssets.Remove(map, [], Assets(("Team Fortress 2", "materials/water/tf_normal.vtf", "tf water"))));
        Assert.False(map.HasPakFile("materials/surf_test/water_n.vtf"));
        Assert.Equal("\"Water\"\n{\n\t\"$normalmap\" \"water/tf_normal\" // keep\n\t$bottommaterial surf_test/water_n\n\t\"Water_DX60\" { \"$bumpmap\" \"water/tf_normal\" }\n}\n", map.ReadPakFile("materials/surf_test/water.vmt"));
        Assert.Equal("\"Water\" { \"$normalmap\" \"surf_test/water_n2\" }", map.ReadPakFile("materials/surf_test/other.vmt"));
    }

    [Fact]
    public void RenamedTexturesStayWhenTheirUsesCannotBeRedirected()
    {
        const string path = "materials/surf_test/light.vtf";
        GameAssetList assets = Assets((Css, "materials/effects/light.vtf", "light"));

        PortContext projected = Map((path, "light"));
        projected.AddEntity(new Entity("env_projectedtexture") { ["texturename"] = "surf_test/light" });
        Assert.Equal(0, MountedAssets.Remove(projected, [], assets));

        PortContext hdr = Map((path, "light"), ("materials/surf_test/light.hdr.vtf", "own hdr"));
        Assert.Equal(0, MountedAssets.Remove(hdr, [], assets));

        // The value is on the next line
        PortContext split = Map((path, "light"), ("materials/surf_test/light.vmt", "\"UnlitGeneric\" { \"$basetexture\"\n\"surf_test/light\" }"));
        Assert.Equal(0, MountedAssets.Remove(split, [], assets));

        // Which of the two Momentum would load can't be told
        PortContext ambiguous = Map((path, "light"));
        Assert.Equal(0, MountedAssets.Remove(ambiguous, [], Assets((Css, "materials/effects/light.vtf", "light"), (CsGo, "materials/effects/light.vtf", "other light"))));
        Assert.Contains($"{path} is a renamed copy", Report(ambiguous));
    }

    [Fact]
    public void RenamedModelFilesStay()
    {
        PortContext map = Map(("models/surf_test/car.mdl", "my car"), ("models/surf_test/car.phy", "car"));
        Assert.Equal(0, MountedAssets.Remove(map, [], Assets((Css, "models/props/car.phy", "car"))));
    }

    [Fact]
    public void ChangedModelsKeepFilesThatDifferBetweenGames()
    {
        (string, string)[] car = [("models/car.vvd", "css car"), ("models/car.dx90.vtx", "car")];
        GameAssetList assets = Assets(
            (Css, "models/car.mdl", "css car"), (Css, "models/car.vvd", "css car"), (Css, "models/car.dx90.vtx", "car"),
            (CsGo, "models/car.mdl", "csgo car"), (CsGo, "models/car.vvd", "csgo car"), (CsGo, "models/car.dx90.vtx", "car"));

        PortContext changed = Map([("models/car.mdl", "my car"), .. car]);
        Assert.Equal(1, MountedAssets.Remove(changed, [], assets));
        Assert.Equal(["models/car.mdl", "models/car.vvd"], changed.ListPakFiles());

        Assert.Equal(3, MountedAssets.Remove(Map([("models/car.mdl", "css car"), .. car]), [], assets));
    }

    [Fact]
    public void BundledListHasTheMountedGamesFiles()
    {
        GameAssetList assets = GameAssetList.Bundled;

        // HL2's own copy, which differs from the one Momentum ships
        Assert.Contains(new GameAsset("Half-Life 2", "materials/concrete/concretefloor014a.vtf"), assets.Find(0xF2489354463BE000));
        Assert.Equal(Css, assets.FindGame("materials/de_aztec/stonework01mossa.vtf"));
        Assert.True(assets.HasSeveralVersions("materials/metal/metalwall058a.vtf"));
        Assert.Null(assets.FindGame("materials/env_cubemap.vtf"));
    }
}
