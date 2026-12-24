namespace MomentumPorter.Tests;

using MomentumPorter.Assets.Sounds;
using MomentumPorter.Assets.Vpk;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.BspConvert;
using MomentumPorter.Options;
using MomentumPorter.Settings;
using MomentumPorter.Steam;
using MomentumPorter.UI.Services;
using MomentumPorter.UI.ViewModels.Pages;
using Xunit;

public class SettingsTests
{
    [Fact]
    public void SettingsRoundTrip()
    {
        using var temp = new TempFolder();
        string path = temp.Combine("sub", "settings.json");
        var settings = new PorterSettings
        {
            MomentumDirectory = @"D:\Momentum",
            KreedzClimbingDirectory = @"D:\KreedzClimbing",
            StudiomdlPath = @"C:\tools\studiomdl.exe",
        };

        settings.Save(path);
        PorterSettings loaded = PorterSettings.Load(path);

        Assert.Equal(settings.MomentumDirectory, loaded.MomentumDirectory);
        Assert.Equal(settings.KreedzClimbingDirectory, loaded.KreedzClimbingDirectory);
        Assert.Equal(settings.StudiomdlPath, loaded.StudiomdlPath);
        Assert.Null(PorterSettings.Load(temp.Combine("missing.json")).StudiomdlPath);
    }

    [Fact]
    public void KreedzClimbingIsTheOverrideElseSteams()
    {
        using var temp = new TempFolder();
        string install = temp.Combine("KZ");
        string content = Path.Combine(install, "kz");
        Directory.CreateDirectory(content);
        File.WriteAllText(Path.Combine(content, "gameinfo.txt"), "\"GameInfo\" {}");

        // The install folder or the kz folder itself
        Assert.Equal(content, new PorterSettings { KreedzClimbingDirectory = install }.ResolveKreedzClimbingContentDirectory());
        Assert.Equal(content, new PorterSettings { KreedzClimbingDirectory = content }.ResolveKreedzClimbingContentDirectory());
        Assert.Null(new PorterSettings { KreedzClimbingDirectory = temp.Combine("nope") }.ResolveKreedzClimbingContentDirectory());

        // Without an override, KreedzClimbing/kz in the Steam libraries
        string steam = temp.Combine("Steam");
        string steamContent = Path.Combine(steam, "steamapps", "common", "KreedzClimbing", "kz");
        Directory.CreateDirectory(steamContent);
        Assert.Equal(steamContent, new PorterSettings().ResolveKreedzClimbingContentDirectory(new SteamLocator(steam)));
        Assert.Null(new PorterSettings().ResolveKreedzClimbingContentDirectory(new SteamLocator(steamRoot: null)));
    }

    [Fact]
    public void StudiomdlIsTheOverrideElseMomentums()
    {
        using var temp = new TempFolder();
        string install = temp.CreateMomentumInstall();
        string studiomdl = Path.Combine(install, "bin", "win64", "studiomdl.exe");

        Assert.Equal(@"C:\tools\studiomdl.exe", new PorterSettings { StudiomdlPath = @"C:\tools\studiomdl.exe", MomentumDirectory = install }.ResolveStudiomdlPath());
        Assert.Null(new PorterSettings { MomentumDirectory = install }.ResolveStudiomdlPath());

        Directory.CreateDirectory(Path.GetDirectoryName(studiomdl)!);
        File.WriteAllBytes(studiomdl, []);
        Assert.Equal(studiomdl, new PorterSettings { MomentumDirectory = install }.ResolveStudiomdlPath());
        Assert.Equal(studiomdl, new PorterSettings { MomentumDirectory = Path.Combine(install, "momentum") }.ResolveStudiomdlPath());
        Assert.Null(new PorterSettings { MomentumDirectory = temp.Combine("nope") }.ResolveStudiomdlPath());
    }

    [Fact]
    public void VvisIsMomentums()
    {
        using var temp = new TempFolder();
        string install = temp.CreateMomentumInstall();
        string vvis = Path.Combine(install, "bin", "win64", "vvis.exe");

        Assert.Null(new PorterSettings { MomentumDirectory = install }.ResolveVvisPath());

        Directory.CreateDirectory(Path.GetDirectoryName(vvis)!);
        File.WriteAllBytes(vvis, []);
        Assert.Equal(vvis, new PorterSettings { MomentumDirectory = Path.Combine(install, "momentum") }.ResolveVvisPath());
    }

    [Fact]
    public void AGamesFolderMayBeItsInstallOrContentFolder()
    {
        using var temp = new TempFolder();
        string install = temp.Combine("Half-Life");
        string cstrike = Path.Combine(install, "cstrike");
        Directory.CreateDirectory(Path.Combine(cstrike, "models"));
        Directory.CreateDirectory(Path.Combine(install, "valve", "models"));
        string path = temp.Combine("settings.json");

        var settings = new PorterSettings();
        settings.SetGameDirectory("cs16", install);
        settings.SetGameDirectory("hl1", Path.Combine(install, "valve"));
        settings.SetGameDirectory("q3", temp.Combine("not q3"));
        settings.Save(path);
        PorterSettings loaded = PorterSettings.Load(path);

        Assert.Equal(cstrike, loaded.ResolveGameContentDirectory(SourceGames.CounterStrike16));
        Assert.Equal(Path.Combine(install, "valve"), loaded.ResolveGameContentDirectory(SourceGames.HalfLife));
        Assert.Null(loaded.ResolveGameContentDirectory(SourceGames.CounterStrikeSource));
        // A folder that isn't the game's is kept as it is, so the build says what's wrong
        Assert.Equal(temp.Combine("not q3"), loaded.ResolveGameContentDirectory(SourceGames.Quake3));

        var noSteam = new SteamLocator(steamRoot: null);
        Assert.Null(SourceGames.WhyNotFound(SourceGames.CounterStrike16, noSteam, contentDirectory: install));
        Assert.Contains("isn't Quake III Arena's baseq3 folder", SourceGames.WhyNotFound(SourceGames.Quake3, noSteam, contentDirectory: temp.Combine("not q3")));
        Assert.Equal("Counter-Strike 1.6 wasn't found in your Steam libraries", SourceGames.WhyNotFound(SourceGames.CounterStrike16, noSteam));

        // Blank removes it, whatever the key's case
        loaded.SetGameDirectory("CS16", " ");
        Assert.Null(loaded.GetGameDirectory("cs16"));
    }

    [Fact]
    public void FindsTheVpksMomentumMounts()
    {
        using var temp = new TempFolder();
        string content = temp.Combine("momentum");
        Directory.CreateDirectory(content);
        Directory.CreateDirectory(temp.Combine("mount"));
        foreach (string vpk in new[] { "hl2_dir.vpk", "ep1_dir.vpk", "ep2_dir.vpk", "tf_placeholder.vpk" })
            File.WriteAllText(temp.Combine("mount", vpk), "");

        string gameInfo = Path.Combine(content, "gameinfo.txt");
        File.WriteAllText(gameInfo, """
            "fallback" "mount/tf_placeholder.vpk"
            // game mount/ep1_dir.vpk
            game mount/hl2_dir.vpk
            game mount/ep2_dir.vpk
            game mount/ep1_dir.vpk
            game mount/missing_dir.vpk
            """);
        Assert.Equal(["hl2_dir.vpk", "ep2_dir.vpk", "ep1_dir.vpk"], SourceGames.MomentumMountedVpks(content).Select(x => Path.GetFileName(x)));

        File.WriteAllText(gameInfo, "");
        Assert.Equal(["hl2_dir.vpk"], SourceGames.MomentumMountedVpks(content).Select(x => Path.GetFileName(x)));
    }

    [Fact]
    public void GoldSrcWadsComeFromTheGameFoldersSet()
    {
        using var temp = new TempFolder();
        string cstrike = temp.Combine("elsewhere", "cstrike");
        Directory.CreateDirectory(Path.Combine(cstrike, "models"));
        var settings = new PorterSettings();
        settings.SetGameDirectory("cs16", cstrike);

        Assert.Equal([cstrike], BspConvertDefaults.FindWadDirectories(new SteamLocator(steamRoot: null), settings: settings));
    }

    [Fact]
    public void ACorruptSettingsFileFallsBackToDefaults()
    {
        using var temp = new TempFolder();
        string path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ not json");

        SettingsService service = SettingsService.Load(path);

        Assert.NotNull(service.LoadError);
        Assert.Null(service.Settings.MomentumDirectory);
    }

    [Fact]
    public void TheMomentumOverrideMayPointAtTheInstallContentOrMapsFolder()
    {
        using var temp = new TempFolder();
        string install = temp.CreateMomentumInstall();
        string content = Path.Combine(install, "momentum");
        string maps = Path.Combine(content, "maps");

        Directory.CreateDirectory(Path.Combine(content, "scripts"));
        File.WriteAllText(Path.Combine(content, "gameinfo.txt"), "\"GameInfo\" {}");

        foreach (string choice in new[] { install, content, maps, install + Path.DirectorySeparatorChar, content + Path.DirectorySeparatorChar })
        {
            Assert.Equal(maps, new PorterSettings { MomentumDirectory = choice }.ResolveMomentumMapsDirectory());
            Assert.Equal(content, PlayerSoundPackJob.FindMomentumContent(choice));

            var momentum = new MomentumInstall(choice);
            Assert.Equal(install, momentum.InstallDirectory);
            Assert.Equal(content, momentum.GameDirectory);
        }

        Assert.Null(new PorterSettings { MomentumDirectory = temp.Combine("nope") }.ResolveMomentumMapsDirectory());
        Assert.Throws<DirectoryNotFoundException>(() => new MomentumInstall(temp.Combine("nope")));
    }

    [Fact]
    public void PresetsKeepDefaultsForMissingProperties()
    {
        using var stream = new MemoryStream("{ \"Game\": \"kzmod\" }"u8.ToArray());
        MapPortOptions options = OptionsPreset.Load<MapPortOptions>(stream);

        Assert.Equal("kzmod", options.Game);
        Assert.True(options.Pack);
        Assert.Throws<InvalidDataException>(() => OptionsPreset.Load<MapPortOptions>(new MemoryStream("nope"u8.ToArray())));
    }

    [Fact]
    public void SettingsPageSavesEveryChange()
    {
        using var temp = new TempFolder();
        string path = temp.Combine("settings.json");
        var page = new SettingsPageViewModel(SettingsService.Load(path), new NoDialogs(), action => action());

        page.KreedzClimbingDirectory = "  ";
        page.StudiomdlPath = @"C:\tools\studiomdl.exe";

        PorterSettings saved = PorterSettings.Load(path);
        Assert.Null(saved.KreedzClimbingDirectory);
        Assert.Equal(@"C:\tools\studiomdl.exe", saved.StudiomdlPath);
        Assert.StartsWith(@"C:\tools\studiomdl.exe doesn't exist", page.StudiomdlStatus);
        Assert.Null(page.SaveError);
    }

    private sealed class NoDialogs : IDialogService
    {
        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(false);

        public Task ShowMessageAsync(string title, string message) => Task.CompletedTask;

        public Task<IReadOnlyList<string>> PickFilesAsync(string title, bool allowMultiple, params FileFilter[] filters) => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);

        public Task<string?> PickSaveFileAsync(string title, string suggestedName, params FileFilter[] filters) => Task.FromResult<string?>(null);

        public Task<bool> ShowMapSoundsAsync(MomentumPorter.UI.ViewModels.Pages.MapSoundsViewModel sounds) => Task.FromResult(false);
    }
}
