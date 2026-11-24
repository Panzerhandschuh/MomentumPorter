namespace MomentumPorter.Steps;

using System.Text;
using MomentumPorter.Assets.Vpk;
using MomentumPorter.Fixes;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;
using MomentumPorter.Settings;
using MomentumPorter.Steam;

/// <summary>
/// Replaces unbuilt cubemaps with the Source SDK 2013 default cubemap (see <see cref="DefaultCubemaps"/>). Needs
/// Momentum's install, found through Steam or the <see cref="PorterSettings"/>, for the cubemap and the materials it
/// mounts. Runs before <see cref="FixMaterialsStep"/>, whose Refract fix depends on the cubemaps the map reflects.
/// </summary>
public sealed class PackDefaultCubemapStep : IPortStep
{
    public string Name => "Pack default cubemap";

    public double Weight => 0.5;

    public Task RunAsync(PortJobContext context)
    {
        MapPortState state = context.Get<MapPortState>();
        PortContext portContext = state.PortContext ?? throw new InvalidOperationException("The map's entities haven't been converted");

        PorterSettings settings = context.TryGet<PorterSettings>() ?? new PorterSettings();
        SteamLocator steam = context.TryGet<SteamLocator>() ?? new SteamLocator();
        if (settings.ResolveMomentumContentDirectory(steam) is not { } momentum)
        {
            context.Report.Warn("Momentum Mod wasn't found, so the map's cubemaps weren't checked; set Momentum's folder in Settings");
            return Task.CompletedTask;
        }

        string hl2Vpk = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(momentum)))!, "mount", "hl2_dir.vpk");
        byte[]? cubemap = null;
        if (File.Exists(hl2Vpk))
        {
            using var vpk = new VpkReader(hl2Vpk);
            cubemap = vpk.Read(DefaultCubemaps.SdkCubemapPath);
        }

        if (cubemap is null)
        {
            context.Report.Warn($"{DefaultCubemaps.SdkCubemapPath} wasn't found in {hl2Vpk}, so the map's cubemaps weren't checked");
            return Task.CompletedTask;
        }

        List<MapParticles.SearchPath> searchPaths = MapParticles.OpenSearchPaths(momentum, steam, settings, context.Log, "materials");
        try
        {
            string? ReadGameVmt(string path) =>
                searchPaths.Select(x => x.Content.Read(path)).FirstOrDefault(x => x is not null) is { } bytes ? Encoding.Latin1.GetString(bytes) : null;

            if (DefaultCubemaps.Apply(portContext, ReadGameVmt, cubemap) is { } result)
                context.Log.Info($"Replaced the map's unbuilt cubemaps with the Source SDK 2013 default cubemap ({result.Written} written, {result.Removed} HDR copies removed)");
        }
        finally
        {
            foreach (MapParticles.SearchPath searchPath in searchPaths)
                searchPath.Dispose();
        }

        return Task.CompletedTask;
    }
}
