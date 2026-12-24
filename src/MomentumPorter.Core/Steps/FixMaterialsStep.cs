namespace MomentumPorter.Steps;

using MomentumPorter.Fixes;
using MomentumPorter.Pipeline;
using MomentumPorter.Porting;

/// <summary>
/// The packed material fixes the submission docs' Rare Issues ask for in Lumper's Pakfile Explorer, where the answer is
/// the same for every map: sky materials Momentum would draw as the error texture (<see cref="SkyMaterials"/>),
/// Refract reflections Source 2013 showed 16 times dimmer (<see cref="RefractEnvmaps"/>), textures with a broken
/// header (<see cref="TextureHeaders"/>), self-illuminated models that lost their tint (<see cref="SelfIllumTint"/>),
/// water that doesn't reflect the sky (<see cref="WaterReflections"/>) and water with settings the map's own game
/// ignored (<see cref="CsgoWaterSettings"/>).
/// </summary>
public sealed class FixMaterialsStep : IPortStep
{
    public string Name => "Fix materials";

    public double Weight => 0.5;

    public Task RunAsync(PortJobContext context)
    {
        MapPortState state = context.Get<MapPortState>();
        PortContext portContext = state.PortContext ?? throw new InvalidOperationException("The map's entities haven't been converted");

        int skies = SkyMaterials.Apply(portContext);
        if (skies > 0)
            context.Log.Info($"Switched {skies} sky material{(skies == 1 ? "" : "s")} to Sky_SDR, since Momentum draws them as the error texture without HDR textures");

        int refracts = RefractEnvmaps.Apply(portContext);
        if (refracts > 0)
            context.Log.Info($"Divided the envmap tint of {refracts} Refract material{(refracts == 1 ? "" : "s")} by 16, since Source 2013's integer HDR showed their reflections that much dimmer");

        int textures = TextureHeaders.Apply(portContext);
        if (textures > 0)
            context.Log.Info($"Repaired the header of {textures} texture{(textures == 1 ? "" : "s")} that Momentum would show as the error texture");

        int tints = SelfIllumTint.Apply(portContext);
        if (tints > 0)
            context.Log.Info($"Tinted the glow of {tints} self-illuminated material{(tints == 1 ? "" : "s")} with $color2, as Source 2013 does");

        int waters = WaterReflections.Apply(portContext);
        if (waters > 0)
            context.Log.Info($"Made {waters} water material{(waters == 1 ? "" : "s")} reflect the sky, as Source 2013 always does");

        int settings = CsgoWaterSettings.Apply(portContext);
        if (settings > 0)
            context.Log.Info($"Removed the CS:GO-only settings of {settings} water material{(settings == 1 ? "" : "s")}, which Source 2013 ignores");

        return Task.CompletedTask;
    }
}
