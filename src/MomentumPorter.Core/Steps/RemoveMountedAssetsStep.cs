namespace MomentumPorter.Steps;

using MomentumPorter.Assets.Vpk;
using MomentumPorter.Fixes;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;
using MomentumPorter.Settings;
using MomentumPorter.Steam;

/// <summary>
/// Lumper's "Remove Game Assets" job, the submission docs' first step: packed files that Momentum mounts from CS:S,
/// CS:GO, TF2, Portal 2 or HL2 are taken out of the map (see <see cref="MountedAssets"/>).
/// </summary>
public sealed class RemoveMountedAssetsStep : IPortStep
{
    public string Name => "Remove mounted assets";

    public Task RunAsync(PortJobContext context)
    {
        MapPortState state = context.Get<MapPortState>();
        PortContext portContext = state.PortContext ?? throw new InvalidOperationException("The map's entities haven't been converted");
        if (portContext.ListPakFiles().Count == 0)
            return Task.CompletedTask;

        Remove(context, portContext);
        return Task.CompletedTask;
    }

    /// <summary>Removes the map's packed files the mounted games ship, and logs how many there were.</summary>
    internal static int Remove(PortJobContext context, PortContext map)
    {
        PorterSettings settings = context.TryGet<PorterSettings>() ?? new PorterSettings();
        SteamLocator steam = context.TryGet<SteamLocator>() ?? new SteamLocator();

        List<MountedAssets.MountedGame> games = MountedAssets.OpenMountedGames(steam, settings, context.Log);
        try
        {
            int removed = MountedAssets.Remove(map, games, GameAssetList.Bundled, context.Cancellation);
            context.Log.Info(removed > 0
                ? $"Removed {removed} packed file{(removed == 1 ? "" : "s")} that the games Momentum mounts have"
                : "No packed files that the games Momentum mounts have");
            return removed;
        }
        finally
        {
            foreach (MountedAssets.MountedGame game in games)
                game.Dispose();
        }
    }
}
