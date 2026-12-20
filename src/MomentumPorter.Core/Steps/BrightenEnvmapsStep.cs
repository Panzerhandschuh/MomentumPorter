namespace MomentumPorter.Steps;

using MomentumPorter.Fixes;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;
using MomentumPorter.Settings;
using MomentumPorter.Steam;

/// <summary>
/// Packs HDR copies of the 8-bit cubemaps the map reflects (see <see cref="LdrEnvmaps"/>). Cubemaps and materials the
/// map doesn't pack are read from Momentum's search paths when its install is found, through Steam or the
/// <see cref="PorterSettings"/>.
/// </summary>
public sealed class BrightenEnvmapsStep : IPortStep
{
    public string Name => "Brighten 8-bit cubemaps";

    public double Weight => 0.5;

    public Task RunAsync(PortJobContext context)
    {
        MapPortState state = context.Get<MapPortState>();
        PortContext portContext = state.PortContext ?? throw new InvalidOperationException("The map's entities haven't been converted");

        PorterSettings settings = context.TryGet<PorterSettings>() ?? new PorterSettings();
        SteamLocator steam = context.TryGet<SteamLocator>() ?? new SteamLocator();
        List<MapParticles.SearchPath> searchPaths = settings.ResolveMomentumContentDirectory(steam) is { } momentum
            ? MapParticles.OpenSearchPaths(momentum, steam, settings, context.Log, "cubemaps")
            : [];
        try
        {
            int cubemaps = LdrEnvmaps.Apply(portContext, path => searchPaths.Select(x => x.Content.Read(path)).FirstOrDefault(x => x is not null));
            if (cubemaps > 0)
                context.Log.Info($"Packed HDR copies of {cubemaps} 8-bit cubemap{(cubemaps == 1 ? "" : "s")}, since Source 2013's integer HDR showed their reflections 16 times brighter");
        }
        finally
        {
            foreach (MapParticles.SearchPath searchPath in searchPaths)
                searchPath.Dispose();
        }

        return Task.CompletedTask;
    }
}
