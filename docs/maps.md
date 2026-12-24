# Maps

Porting maps made for other games: Source maps (Kreedz Climbing Mod, CS:GO with GOKZ, Counter-Strike: Source) in the porter itself, Quake 3 and GoldSrc maps through BSPConvert. See the [README](../README.md) for an overview.

## Command line

The verbs `sounds` and `weapon` build asset packs (see [weapons.md](weapons.md) and [player-sounds.md](player-sounds.md)), and `review` checks a map against Momentum's entity tools (see [Entity review](#entity-review-and-next-steps)). Without a verb, the arguments are a map to port:

```
MomentumPorter-CLI <input.bsp> <output.bsp> [--game kzmod|gokz|css] [--compress] [--nozones] [--game-dir <folder>] [--momentum-dir <folder>]
MomentumPorter-CLI review <map.bsp> [--steps]
```

`--nozones` skips writing a zone file from GOKZ's timer entities (as it does for Quake 3 maps), for zoning the map in
game instead. In the app it's the **Convert zones** checkbox, shown while the queue has a Source map that may be a GOKZ
one; Quake 3 maps have BSPConvert's own **No zones**.

`--game-dir` is the source game's folder (the one with `gameinfo.txt`), for game files the map relies on, such as
shared soundscapes. It defaults to the folder above the input's `maps` folder, or for KZ maps from elsewhere, Kreedz
Climbing's folder in your Steam libraries.

`--momentum-dir` is the Momentum Mod install to check the map against (what it mounts and the particles it loads).
It defaults to the folders set in the app's Settings page, then the Steam install.

The output is written as a new file, uncompressed unless `--compress` is given, and the tool prints what it converted
and anything it couldn't, then the entity review and the steps left to submit the map. It doesn't pack assets; the
desktop app does. Packed files named after the map, such as cubemap materials, aren't renamed, so keep the map's name
or rename it with Lumper afterwards.

## Desktop app

`src/MomentumPorter.UI` (`MomentumPorter-UI.exe`) does what `pack_for_momentum.bat` did, with a window: drop maps on it
(or pass them on the command line), pick options, Run. Each queued Source map is ported, packed with bspPack
(`-M -C`) if it's a Kreedz Climbing map (always, since Momentum doesn't mount KZ; the games it mounts, CS:S, CS:GO,
TF2 and Portal 2, need no packing) and copied into Momentum's `momentum/maps` folder, one map at a time. Everything happens in a temp work folder
and the map is only moved into `maps/` once every step succeeded, so a failed or cancelled map never leaves a broken
file there. An installed map of the same name is replaced. The game a Source map was made for is detected from its
entities. The options panel only shows the options for the kinds of map in the queue, and the rarely needed ones only
with its **Advanced** toggle on. Files the conversion writes next to the map, such as GOKZ's `zones/local/<map>.json`,
go along with it.

- **Maps**: the queue (status per map, detected kind and game), the options form (generated from the
  `[PortOption]` attributes on `MapPortOptions` and `BspConvertOptions`), and the log, report and next steps of the
  selected map. A ported map whose entities still need changing by hand in game gets a warning line in the queue
  (see [Entity review](#entity-review-and-next-steps)); the clipboard button on a Source map checks it as it is,
  without porting, and the play button on a map ports only that one. Options can be saved and loaded as JSON presets. Quake 3 and GoldSrc maps in the queue go through
  BSPConvert instead (its options follow the Source map options in the same list) into Momentum's game folder.
- **Settings**: Momentum's and Kreedz Climbing's folders (found in your Steam libraries unless overridden), the
  studiomdl executable (Momentum's own unless overridden), the work folder, the output folder packs fall back to when
  Momentum isn't found, and which known games were found. Saved to `%AppData%/MomentumPorter/settings.json`.
- **Weapons**: pick a game mode and the Momentum weapon to replace, then the game and the weapon that goes in its
  place, and build the pack (see [weapons.md](weapons.md)).
- **Player Sounds**: pick every game mode or one, a game (and a Quake 3 character or CS:GO team), then build the
  pack (see [player-sounds.md](player-sounds.md)).
- **Player Models**: placeholder; see [player-models.md](player-models.md) for the feasibility study.

## Packing assets

A Windows build of bspPack with the fixes these ports need comes with the porter (`bspPack/` next to the app, from
[tools/bspPack](../tools/bspPack)), and the porter sets it up for each map's game. bspPack reads the game folder it
packs from in its `config.ini` and runs bspzip from `<game folder>/../bin/win64`, so before each pack the porter
writes, in `%LocalAppData%/MomentumPorter/bspPack`:

- `bin/win64`, a junction to Momentum's `bin/win64` for its bspzip.
- `<game>/gameinfo.txt`, a stub game folder that searches only the game's own content, so nothing Momentum already has
  (its own content, HL2's, the games it mounts) gets packed.
- `<game>/vpk`, the game's VPKs extracted, since bspPack only packs loose files. This happens on the first pack (KZ's
  are 2.3 GB and take a few minutes) and again when the VPKs change.

It then writes bspPack's `config.ini`, pointing at the stub, and its `ResourceConfig.ini`, excluding the game's loose
files that a VPK searched before them shadows (the game never loads them, and Momentum has the VPK's copy). Half of
KZ's own files are CS:S's and CS:GO's, so the packed map goes through the mounted assets fix [below](#automatic-fixes)
again before it's compressed:

| Game | Searches | Excludes loose files shadowed by |
|---|---|---|
| Kreedz Climbing | `kz_textures`, `kz_sounds` and `kz_misc` extracted, then the loose `kz` folder | KZ's HL2 VPKs |

Only Kreedz Climbing maps are packed (`IGameProfile.PacksAssets`): Momentum mounts CS:S and CS:GO, so their maps keep
whatever their authors packed and the pack step just logs that. Kreedz Climbing is found in your Steam libraries unless
its folder is set in Settings. KZ maps from outside KZ's `maps` folder also get their shared soundscapes from that KZ
folder.

## Quake 3 and GoldSrc maps

Quake 3 (`.bsp`/`.pk3`) and GoldSrc (Half-Life, CS 1.6; `.bsp`/`.zip`) maps are converted in process with
[BSPConvert](https://github.com/momentum-mod/BSPConvert) (the `external/BSPConvert` submodule, see [building.md](building.md)). The CLI
takes BSPConvert's options under the
same names (`--wads`, `--subdiv`, `--scale`, `--nopak`, `--prefix`, `--maps`...; see `--help` or BSPConvert's README):

```
MomentumPorter-CLI <map.pk3|map.bsp|maps.zip> <outputGameDir> [BSPConvert options]
MomentumPorter-CLI "...aseq3\pak0.pk3" "...\Momentum Mod Playtest\momentum" --maps q3dm1
MomentumPorter-CLI "...\Half-Life\cstrike\maps\kz_persia.bsp" "...\Momentum Mod Playtest\momentum"
```

The output is a game folder: the map goes into `maps/<prefix><name>.bsp`, Quake 3 timer zones into
`maps/zones/local/`, and with `--nopak` materials (and GoldSrc sounds and models) into their folders. BSPConvert writes
into the job's temp folder first and the files are copied over at the end, replacing existing ones like BSPConv.exe does
(the app asks instead). The log is BSPConvert's own, and its warnings are repeated in the report at the end.

What BSPConvert would otherwise need to be told is filled in from Steam:

- `--wads`: the Half-Life install's folders, the map's own mod first (when it's in one), then `cstrike` and `valve`,
  each followed by its `_downloads` folder.
- `--studiomdl`: Momentum Mod's `bin/win64/studiomdl.exe`, which compiles the models GoldSrc entities use. The app
  takes the Settings page's studiomdl instead when one is set there.
- `--vvis`: Momentum Mod's `bin/win64/vvis.exe`, which computes the visibility of Quake 3 maps compiled without it
  (often because they leak), so they don't draw the whole map from everywhere. `--vis` (**Visibility** in the app's
  Quake 3 options) picks how: `auto` (the default) runs the full computation unless a quick fast pass shows it would
  take too long, as it does on maps with large open areas; `full`, `fast` and `none` force one.
- Quake 3's base content: BSPConvert reads the textures, shaders and sounds maps share with the base game from a
  `Q3Content` folder next to the program, and mods' and expansions' from `Q3Mods/<mod folder>`, and packs what a map
  uses from them into the map. The porter extracts Quake 3's `baseq3/pak*.pk3` into `Q3Content` first (about 700 MB,
  once), and the pk3s of every mod folder next to `baseq3` into `Q3Mods` (Team Arena's `missionpack` is about 600 MB;
  `defrag` is skipped, since maps don't use its content). The install is the Quake 3 folder set on the Settings page,
  or else Steam's, and the folders are extracted again when the pk3s change. Folders filled by hand are left as they
  are. `--noq3content` turns that off.
- The Quake 3 game (`--q3mod`, **Game content** in the app's Quake 3 options): BSPConvert picks the mod a map needs
  from the textures it uses that neither it nor Quake 3 has, and logs which one ("Using Team Arena's content..."). The
  dropdown (or `--q3mod missionpack`, `--q3mod baseq3`) overrides that. Files are looked up in the order Defrag's
  engine (oDFe) searches them: the mod's before Quake 3's, and the map's pk3 before or after Quake 3's paks depending
  on how its name sorts against `pak0.pk3`; where two shader scripts define a shader, the one searched first wins.
- Textures a map draws that none of that has come from other maps' pk3s. BSPConvert lists them in a warning; download
  the map's dependencies from [ws.q3df.org](https://ws.q3df.org/) and extract them into `CustomContent` as described
  in its `readme.txt`.
- In the app, the output folder defaults to Momentum's `momentum` folder.

GoldSrc bhop maps make their blocks touch-activated `func_door`s (or `func_button`s) that drop the player into a
teleport. After converting a GoldSrc map, the porter turns those into `func_bhop`s that teleport the player to the same
destination once they've stood on the block too long, keeping the teleport's angle and velocity settings (`Fix bhop
blocks` in the app's GoldSrc options, `--noblockfix` to turn it off). A block counts when the player can fall from it
into a `trigger_teleport` without landing on anything solid first, so this also finds blocks over a pit, which
Momentum's runtime block fix misses because it only looks for teleports the block dips into as it drops. Named blocks lose their name and outputs, which the report warns about.

GoldSrc maps are lit and their textures brightened as Half-Life's 25th anniversary update draws them with the video
settings in the app's GoldSrc options: **Gamma** and **Brightness** (`--gamma`, `--brightness`), plus **Light gamma**,
**Texture gamma** and **Overbright lighting** among the advanced ones (`--lightgamma`, `--texgamma`, `--nooverbright`).
They default to the game's own (gamma 2.2, brightness 0, overbright on). A map made with an older config (gamma 2.5,
brightness 1) has much brighter shadows with those, so set them to match. Leave overbright on unless matching
`gl_use_shaders 0`: Half-Life's shaders draw it whatever `gl_overbright` says, so an old config's `gl_overbright 0`
changes nothing.

Quake 3 maps' lightmaps and light grid are lit the same way, for Quake 3's video settings in the app's Quake 3 options:
**Gamma** (`--q3gamma`, `r_gamma`, 0.5-3), which brightens dark lighting most, and **Map overbright bits**
(`--mapoverbrightbits`, `r_mapOverBrightBits`, 0-4), which draws lighting 2^n as bright (external lightmaps excepted,
as in Quake 3). They default to Quake 3's own (1 and 2), which convert maps exactly as bright as before they were
options; raise them for a map that looks too dark. Unlike Quake 3's gamma, these leave textures alone.

A high gamma or brightness also brings out the steps between the darkest luxels, so dark lighting turns splotchy.
**Clamp dark shadows** in the app's BSPConvert options (`--clampdarkshadows` in the CLI) evens those areas out for
both games. It passes BSPConvert `--minlight 4`, which lifts lightmaps and model lighting to at least 4 (of 255, per
color channel, like the map compilers' `-minlight`) before the settings above; on GoldSrc maps, switchable lights'
styles add to it without getting it too. The value is fixed because the setting is very sensitive: 4 fixes the
shadows of maps whose gamma was raised a lot while barely changing the rest. It's off by default.

GoldSrc filters every texture unless texture filtering is turned off in its video options, which some maps are made for,
with pixelated or dithered textures that look blurry filtered (kz_lain). **Point sampled textures** in the app's GoldSrc
options (`--pointsample`) draws them unfiltered and without mips, as GoldSrc does with filtering off.

In code, `BspConvertOptions` (`src/MomentumPorter.Core/BspConvert/`) mirrors BSPConvert's options with the same defaults,
with `[PortOption]` metadata grouped General / Quake 3 / GoldSrc / Animated textures for the generated options form, and
`ToConverterOptions` maps them onto BSPConvert's `BSPConverterOptions` as its command line does. `BspConvertJobs.Create`
builds the job (`BspConvertStep`, `BhopBlockFixStep`, then `CopyConvertedFilesStep`); `BspConvertState` lists the converted maps and zone
files. `Pk3Inspector.ListMaps` lists the maps in an archive for a map picker (`BspConvertOptions.Maps`).

BSPConvert can't be cancelled midway: a cancelled job stops before the next map of an archive, and a map that has started
converting finishes first. Conversions run one at a time, since BSPConvert extracts each input to `%TEMP%\<input name>`.
GoldSrc maps don't get timer zones, and `--scale` isn't supported for them.

## Games

| `--game` | Game |
|---|---|
| `kzmod` | Kreedz Climbing Mod |
| `gokz` | Counter-Strike: Global Offensive (GOKZ) |
| `css` | Counter-Strike: Source |

Each game is an `IGameProfile` in `src/MomentumPorter/Games/<Game>/`, registered in `GameProfiles.All`. Profiles work on
a `PortContext`, which provides the entities and generic operations such as `SplitByBrush` and `RewriteOutputs`.

The game is detected from the map (`SourceGameSniffer`): KZ Mod's own entity classes, GOKZ's `climb_*` names, and
Counter-Strike entities (spawns, buy zones...) in a version 19/20 BSP for CS:S or a version 21 one for CS:GO (a CS:GO
map without GOKZ entities goes through the GOKZ profile, which only adds the cascaded shadow light and zones nothing).
Failing those, the game folder the map sits in, then its name (`kz_` KZ Mod, `bhop_`/`surf_` CS:S), with a warning.

Whatever the game (but KZ Mod), a Source map named `bhop_*` or `kz_*` gets the bhop block fix baked in after the
profile ran
(dropping `func_door`/`func_button` blocks over a teleport become `func_bhop`s, see
[Quake 3 and GoldSrc maps](#quake-3-and-goldsrc-maps)), since those are the maps Momentum's own runtime block fix
would run on.

### Kreedz Climbing Mod

- `trigger_bhop_teleport` becomes `trigger_momentum_bhop`.
  - `allowedtime` becomes `TimeLimit`. KZ's "keep angles" (32) and "keep velocity" (64) spawnflags become
    `UseDestinationAngles` and `ResetVelocityOnTeleport`.
  - KZ applies `mbhoprestrictions` 1 and 2 to each brush ("area") of the trigger, so those triggers are split into one
    entity per brush. Restrictions become `LandingLimit 1` with these spawnflags:
    - 1 (can't land in the same area twice in a row): 5, reset when landing anywhere else
    - 2 (can't land in any area twice): 3, reset when landing on something that isn't a bhop trigger. KZ also resets
      when landing in a different trigger, which Momentum can't express yet.
    - 3 (can't land in the trigger twice): 5, not split
- `func_brush_kzmod` becomes `func_brush`. Without spawnflag 4096 it starts disabled.
- `trigger_teleport` resets velocity unless KZ's "keep velocity" spawnflag (64) is set. With spawnflag 512 ("only
  allowed players"), it starts disabled unless 4096 is also set.
- Inputs that allow players to use those entities (`AddAllowedPlayer`, `RemoveAllowedPlayer`, `TogglePlayer`,
  `ResetPlayer`) become `Enable`, `Disable` and `Toggle`, since Momentum is single player. Team inputs are left alone.
- On maps with HDR lighting, a `logic_auto` sets KZ's (Source 2013's) tonemap defaults on the `env_tonemap_controller`,
  adding one if needed, unless the map sets them itself on spawn. Bloom scales are doubled, since Momentum draws bloom
  at half strength.
- KZ loads the soundscape files in its manifest for every map, but Momentum only loads its own and the map's
  `scripts/soundscapes_<map>.txt`. The soundscapes a map uses from KZ-only files (e.g. `soundscapes_soul4.txt`) are
  copied into its packed soundscape file, after the map's own soundscapes. Upstream bspPack replaces a packed
  soundscape file with the game's loose one and doesn't pack its sounds, so pack with a bspPack that keeps it.

### Counter-Strike: Global Offensive (GOKZ)

For CS:GO maps made with GOKZ's [mapping API](https://github.com/KZGlobalTeam/gokz/wiki/Mapping-API), which gives
meaning to targetnames and `kz_mapping_api.fgd` keyvalues on stock entities. The trigger rules only apply to brush
`trigger_multiple`s whose name matches, exactly for `climb_teleport`, `climb_anti_bhop` and `climb_bhop_reset` and
in any case for `climb_anti_checkpoint`, `climb_anti_pause` and `climb_anti_jumpstat`, as GOKZ matches them. Converted triggers keep `model`, `targetname`,
`StartDisabled`, `solid`, `origin`, `filtername`, `hammerid` and their outputs, lose every other keyvalue (the
`climb_*` ones included), and are tagged `_ported_by_tools 2` so the in-game tools know they're done.

- `climb_teleport` with `climb_teleport_type` 0 (Normal) becomes `trigger_momentum_teleport`, keeping its spawnflags
  (1 if it has none). `climb_teleport_destination` becomes `target`, `climb_teleport_delay` (if above 0) becomes
  `TeleportDelay`, `climb_teleport_reset_speed` (default on) becomes `VelocityMode` 1 (reset) or 0 (retain), always
  written since Momentum retains by default, and `climb_teleport_use_dest_angles` (default on) becomes `UseLandmarkAngles`.
- `climb_teleport` with type 1 (Multi Bhop), 2 (Single Bhop) or 3 (Sequential Bhop) becomes `trigger_momentum_bhop`
  with `LandingLimit` 0 for multi bhops, 1 otherwise, and spawnflags 1 (reset on activate) for multi bhops, 3 (also
  reset when landing on something that isn't a bhop trigger) for sequential ones and 7 (also when landing on another
  bhop trigger) for single ones. GOKZ forgets every bhop a player used once they land off them; a single bhop only
  teleports a player landing again on the last one they left, a sequential one any of them. `climb_teleport_delay` becomes
  `TimeLimit`, at least 0.08 (GOKZ's minimum) and always written, otherwise `sv_bhop_time_limit` would apply. Reset speed
  and destination angles become `ResetVelocityOnTeleport` and `UseDestinationAngles`.
- `climb_anti_checkpoint` becomes `trigger_momentum_disallowcheckpoint`, keeping its spawnflags.
- `climb_anti_bhop` becomes `trigger_momentum_limitmovement` with the limit bhop spawnflag (524288) added to its own, and
  `climb_anti_bhop_time` (default 0.2) as `BhopCooldown`. A time of 0, which in GOKZ blocks jumping altogether, gets the
  limit jump spawnflag (131072) instead, since a `BhopCooldown` of 0 limits nothing.
- `climb_anti_pause`, `climb_anti_jumpstat` and `climb_bhop_reset` are removed, since Momentum has nothing like them.
- The worldspawn's `climb_mapping_api_version` is removed.
- `filter_activator_context`s get a value. CS:GO's checks one context name (`ResponseContext cpA2`) and passes when
  the activator's value for it is above 0, so maps keep progress with `AddContext cpA2:1` and clear it with `cpA2:0`
  (checkpoint teleports, double hop blocks). Momentum's takes `name:value` and never passes a bare name, so the filter
  becomes `cpA2:1`, using the one value above 0 the map's `AddContext` outputs give that context (1 when none do). A
  context the map sets to several values above 0 is left as it was, with a warning.
- Anti-crouch sections become `trigger_momentum_limitmovement` with the limit crouch spawnflag (262144). In CS:GO they
  are a `trigger_teleport` filtered on a context, with a `trigger_multiple` right above it (its bottom the teleport's
  top) whose only outputs are `OnEndTouch` `AddContext`s setting that context: crouching on the floor pulls the top
  of the player's hull out of the trigger and the teleport takes them. The teleport keeps its model and spawnflags
  and loses `target`, `filtername`, its other teleport keyvalues and its outputs (they ran on the players it
  teleported); the trigger is removed once no filter on its contexts is used.
- A `trigger_teleport` that stops the player with a `RunScriptCode` output gets `VelocityMode` 1 (reset) instead, since
  Momentum doesn't run VScript. The output has to be its own `OnStartTouch`, `OnEndTouch`, `OnTrigger` or
  `OnStartTouchAll` on `!activator`, at most 0.1 seconds late, running `self.SetVelocity(Vector(0,0,0))` or
  `activator.SetVelocity(activator.GetVelocity() * 0)` (spaces and a `;` allowed), and the teleport can't have a
  `VelocityMode` already. Code that didn't run in CS:GO either, like `Vector(0.0.0)`, is left alone.
- Other `RunScriptCode` outputs setting the velocity of whoever touched a trigger fire Momentum's `player_speed`
  instead, mostly jump pads like `self.SetVelocity(Vector(self.GetVelocity().x, self.GetVelocity().y, 500))`. Each
  axis set to a number gets a `player_speed` (named `porter_speed_<axis>_<speed>`, shared by every output setting it)
  with spawnflags "launcher" and that axis (256 + 4, 16 or 64), whose `Fire` sets the player's velocity on that axis
  once and leaves the others alone; axes kept as `GetVelocity().x` etc. aren't touched. The output keeps its delay and
  fire count, so the velocity changes at the same moment as in CS:GO. The output has to be a `trigger_*`'s
  `OnStartTouch`, `OnEndTouch`, `OnTrigger`, `OnStartTouchAll` or `OnEndTouchAll` on `!activator`, the trigger has to
  let only players through (spawnflags 1 without 2, 4, 8, 16 or 64, since `player_speed` always launches the player)
  and have no `VelocityMode`, and the script has to be `self.` or `activator.SetVelocity(Vector(a, b, c))` with each
  axis a number or that same axis's own `GetVelocity()` (spaces and a `;` allowed). Anything else, like multiplying
  the velocity, stays for the review's VScript item.
- `trigger_playermovement`s with "Disable jump while in trigger" (spawnflag 8192, kz_dontjump's no-jump zones), which
  Momentum's `trigger_playermovement` doesn't have, become `trigger_momentum_limitmovement` with the limit jump
  spawnflag (131072), keeping their other trigger spawnflags, name, filter and outputs. One that also auto-ducks (2048)
  or auto-walks (4096), which Momentum's does, keeps doing that without the 8192, and gets a
  `trigger_momentum_limitmovement` on the same brushes, with its `targetname`, `parentname`, `filtername` and
  `StartDisabled`, for the jumps. "Disable auto player movement" (128) is an HL2 flag that does nothing for players
  here, and is dropped.
- An `env_cascade_light` is added when the map has none (the CSM Fix), so cascaded shadow maps work. It follows the map's `light_environment`; a map without one is left alone, with a warning.

Momentum's timer comes from a zone file rather than entities, so the timer entities become
`zones/local/<map>.json` next to the ported BSP (Momentum reads local zones from `maps/zones/local/`), unless
**Convert zones** is off (`--nozones`):

- The main course is `climb_startzone`/`climb_endzone` (`trigger_multiple`) and `climb_startbutton`/`climb_endbutton`
  (`func_button`), bonus X `climb_bonusX_startzone` etc. Several start or end entities become regions of one zone.
- Zone triggers become zones of the same shape: one region per brush, its outline clipped by the brush's vertical sides.
- Buttons become box zones reaching 32 units past the button sideways and up, and 64 down.
- GOKZ times a course whenever its timer button is pressed, so many maps start or end it with a `trigger_multiple`
  whose `OnStartTouch`, `OnStartTouchAll` or `OnTrigger` presses the timer button, or a `func_button` whose `OnPressed`
  does, with the timer button itself hidden out of reach. Those triggers become zones of their own shape and those buttons
  zones around them, alongside the timer button's zone. Other entities that press a timer button are listed as warnings.
- Each start zone teleports to the course's `climb_start`/`climb_bonusX_start`. Without one, the main course uses the
  map's first spawn point and bonuses the bottom middle of their start zone.
- Bonuses are numbered without gaps, as Momentum requires, and at most 25 are kept.

Not reproducible, and listed as warnings:

- Timer buttons: the timer starts on leaving the zone around the start button and stops on touching the end button's
  zone, without pressing anything.
- `climb_teleport_reorient_player` and `climb_teleport_relative`: those triggers teleport to the destination as is.
- Courses with no start or end aren't zoned; without a main course, no zone file is written.

### Counter-Strike: Source

CS:S surf, bhop and kz maps use stock entities Momentum already runs, so the profile only bakes in the model scale
fix every CS:S map needs, tagging the props `_ported_by_tools 2`: older Source games squared a prop's `ModelScale`, so
`prop_dynamic`, `prop_dynamic_override` and `prop_dynamic_glow` with a scale other than 1 get `ScaleType 1`
(non-hierarchical), which brings that behaviour back. Props with a collision model are skipped; the porter looks for
the model's `.phy` in the map's pak file and then in CS:S's files (found through Steam or the Settings page). Without
CS:S the fix is applied anyway, with a warning. CS:GO maps don't need it, since CS:GO doesn't square the scale.

The bhop block fix applies to Source maps by name and `persist` on gravity triggers by game (see [Automatic fixes](#automatic-fixes)).
Everything else needs someone in game and is left to the entity review below.

## Automatic fixes

After the game profile, `ApplyProfileStep` applies the bhop block fix, and `FixEntitiesStep`, `RemoveMountedAssetsStep`,
`PackDefaultCubemapStep`, `FixMaterialsStep`, `BrightenEnvmapsStep` and `PackParticlesStep` (`src/MomentumPorter.Core/Fixes/`) apply what Lumper's Entity Review tab and Pakfile Explorer
would otherwise ask for by hand, or what would otherwise go unnoticed, where the answer is the same for every map. GoldSrc maps converted with BSPConvert get the entity fixes too
(`GoldSrcEntityFixStep`).

- **Bhop blocks** (`BhopBlocks`, Source maps named `bhop_*` or `kz_*`, the ones Momentum's runtime block fix runs
  on): touch-activated `func_door`s and `func_button`s that drop the player into a teleport become `func_bhop`s in the
  BSP, as described for GoldSrc maps above.

- **Dead entities** (`DeadEntities`): entities Lumper's rules (`resources/EntityRules_Momentum.json`) deny because
  they do nothing in Momentum, and whose removal can't change gameplay: level transitions (`trigger_changelevel`,
  `trigger_transition`; not `info_landmark`, which landmark teleports use), `point_servercommand` (CS:S surf maps set `sv_airaccelerate` with it;
  Momentum's cvars are per mode and the max velocity comes from the zones), `game_ui`, `logic_console`, `logic_convar`,
  the event listeners, achievements, commentary, gamestats and test entities, `weapon_cubemap`, the flashbang and smoke
  grenade, and the Counter-Strike round entities Momentum's server doesn't link (`func_buyzone`, `func_bomb_target`,
  `func_hostage_rescue`, `func_vip_safetyzone`, `hostage_entity`, `info_map_parameters`). Denied entities that need
  *replacing* (the deprecated Momentum triggers, `env_surface_teleport`) and the Warn list (weapons, jails, timers)
  are left to the review.
- **env_global** (`GlobalStates`): carries a state across level transitions, so Lumper denies it. Within a map it can
  still gate a `logic_auto` (which only fires while its `globalstate` is on), so those are kept with a warning and the
  rest removed. BSPConvert's GoldSrc ports are the usual source: it turns the states multisources read into
  `logic_branch`es (`__goldsrc_global_<state>`) and leaves the `env_global`s as spare targets.
- **Gravity triggers** (`GravityPersistence`): every Source game before CS:GO, and GoldSrc, kept a `trigger_gravity`'s
  change after leaving the trigger; Momentum reverts it unless the trigger says `persist 1`. Lumper's rule and the
  review checklist say ports from those games need it, so profiles whose `GravityPersists` is true (all but GOKZ) set
  it on triggers that don't say either way and tag them `_ported_by_tools`.
- **Mounted assets** (`MountedAssets`): Lumper's Remove Game Assets job. A packed file that Counter-Strike: Source,
  CS:GO, Team Fortress 2, Portal 2 or Half-Life 2 ships at the same path with the same bytes is removed; one that
  differs is a deliberate replacement and is kept with a warning. The games' files are known by hash from a list that
  comes with the porter (`GameAssetList`), so the games don't have to be installed, and HL2's match although Momentum's
  own copy of HL2 was rewritten. Installed games' VPKs are compared too, for what the list lacks (HL2's and TF2's
  sounds, `materials/tools`). Textures packed under another name are removed as well once the map's materials name the
  original, or kept with a warning when something else uses them. `materials/maps/`, `maps/` and `resource/overviews/`
  are the map's own and skipped. `tools/build-game-assets.cs` rebuilds the list from Lumper's `AssetManifest.rsv`.
- **Default cubemap** (`DefaultCubemaps`, in `PackDefaultCubemapStep`): maps compiled without running
  `buildcubemaps` reflect vbsp's placeholders, a copy of `cubemapdefault` for every `env_cubemap`, made from the
  skybox or black when the compiler couldn't read it. Source 2013 games show them with their own default cubemap, and
  Momentum's is much brighter, so water and other reflections came out far shinier (sj_celeriix). On BSP 17-20 maps
  whose packed `c<x>_<y>_<z>` textures are all still copies of their folder's `cubemapdefault` (or that have none),
  and where a world material reflects `env_cubemap` or a map cubemap (read from the pak file, then Momentum's search
  paths, following `patch` includes), the placeholders and `cubemapdefault.vtf` get the Source SDK 2013 default
  cubemap from Momentum's `mount/hl2_dir.vpk`, also under the map's current name if it was renamed, and their
  `.hdr.vtf` copies are removed so HDR loads it too. It runs before `FixMaterialsStep`, so the Refract fix no longer
  sees the placeholders' float cubemaps.
- **Sky materials** (`SkyMaterials`, in `FixMaterialsStep`): the submission docs' Missing Skyboxes fix. Momentum draws
  the `Sky` shader as `Sky_HDR` whenever HDR is on, which only samples `$hdrbasetexture` or `$hdrcompressedtexture`,
  so a packed `materials/skybox/*.vmt` with `Sky` (or `Sky_HDR_DX9`) and nothing but a `$basetexture` shows the error
  texture (surf_vale2). Those switch to `Sky_SDR`, which draws `$basetexture`; the rest of the file is kept as written.
- **Texture headers** (`TextureHeaders`, in `FixMaterialsStep`): some tools write VTFs that claim more resources than
  their header has room for. CS:S loads them, Momentum shows the error texture (surf_summit's orange leaves). The
  count in packed textures is lowered to what the header holds.
- **Self-illumination tint** (`SelfIllumTint`, in `FixMaterialsStep`): `VertexLitGeneric` tints the self-illuminated
  part of a model with `$color2` in Source 2013 but not in Momentum, so coloured glowing models come out white
  (surf_summit's crystals). On BSP 17-20 maps, `$color2` is multiplied into `$selfillumtint`. Materials whose proxies
  animate either one, or that use `$blendtintbybasealpha`, are left alone.
- **Water reflections** (`WaterReflections`, in `FixMaterialsStep`): Source 2013 always reflects the 2D skybox in
  water, Momentum only with `$reflect2dskybox`, so shallow water can disappear (surf_summit's river). On BSP 17-20 maps
  the packed materials of the map's water volumes get the key, unless they set it themselves. Water that uses a game
  material without a packed patch can't be changed this way.
- **CS:GO water settings** (`CsgoWaterSettings`, in `FixMaterialsStep`): `Water` materials taken from CS:GO can set
  `$lightmapwaterfog`, `$flowmap` and `$simpleoverlay`, which Source 2013 ignores and Momentum applies, so the water
  looks different than in CS:S (surf_starlight). On BSP 17-20 maps they're removed from packed materials.
- **8-bit cubemaps** (`LdrEnvmaps`, in `BrightenEnvmapsStep`): Source 2013 and CS:GO multiply cubemap samples by 16 in
  HDR, including those of custom 8-bit cubemaps without a `.hdr.vtf`; Momentum doesn't, so their reflections come out
  16 times dimmer (surf_starlight's snow loses its glints). On maps with HDR lighting, every 8-bit cubemap that a
  packed or world material names in `$envmap` gets a float `.hdr.vtf` copy with the boost baked in, packed in the map.
  The cubemap is read from the pak file, then Momentum's search paths. Cubemaps that another shader also reflects
  (Refract and Water, which sampled them differently) are left alone, as are the map's own `env_cubemap`s.
- **Particle manifest** (`MapParticles`, in `PackParticlesStep`): Momentum only loads the particle files its own
  `particles/particles_manifest.txt` lists, plus the map's `maps/<map>_particles.txt`, so a TF2 map's
  `info_particle_system`s using TF2 effects Momentum doesn't list draw nothing (sj_bright's torches use
  `buildingdamage_fire3` from TF2's `buildingdamage.pcf`). The step reads the particle systems the map's entities name
  (`effect_name`, `particle_name`) and drops the ones Momentum's manifest already loads. It reads that manifest
  through Momentum's search paths, as the game does: its own folder and the `mount/` VPKs its `gameinfo.txt` mounts,
  then TF2, CS:S, CS:GO and Portal 2. For each remaining system it finds the file that defines it, in the map's pak
  file first and then the same search paths. Within a game, the file the game's own manifest lists wins over fallbacks
  such as `_dx80` copies, and only files directly in `particles/` count, since the game reads no others. Those files
  are added to the map's packed manifest, keeping what it lists (also under the map's old name when it's renamed).
  A file whose path Momentum would load from somewhere earlier is left out with a warning (TF2's `explosion.pcf`
  loses to EP2's), as are systems no installed game defines. The games a map's particles come from need to be under
  required games on the submission form like the rest of its mounted assets.

Not automated, because each needs a look at the map: teleport velocity modes (Reset, Keep Negative Z), boost trigger
fixes (which scenario a boost is), landmark teleport angles, jail `logic_timer`s, weapons and `game_player_equip` in
jails, slow `func_button`s (spawnflag 1), music into `sound/music`, textures to shrink or remove, and the cubemap
folder of a renamed map (its materials' names live in the BSP's texture data as well as the pak file, which Lumper's
Update filename-specific Content rewrites). The review below lists them.

## Entity review and next steps

After the profile, `ReviewEntitiesStep` goes through the map the way Momentum's
[entity tools](https://docs.momentum-mod.org/guide/map_submission/fixing_entities/) and
[review checklist](https://docs.momentum-mod.org/guide/map_submission/review_checklist/) would
(`EntityReview.Analyze`, `src/MomentumPorter.Core/Review/`). Each fix or check becomes a `ReviewItem` with how many
entities it applies to, how many are already dealt with (tagged by the tools or the porter, or fine as they are), where
the rest are fixed (the in-game tools for teleports and boosts; Lumper or porting again for the others) and a docs
link. Pending items that aren't notes go in the report as warnings, into the queue item's warning line ("Needs manual
entity changes: 3 boost triggers, ...") and into the **Next steps** tab:

| Tool | Severity | Found | Done when |
|---|---|---|---|
| Invalid entities | required | entities Lumper denies for doing nothing (`DeadEntities`) | removed |
| env_global | required | `env_global`s | removed (ones a `logic_auto` reads need that `logic_auto` changed first) |
| Bhop Trigger Fix | note, in game: only maps whose triggers overhang their blocks or lie on slopes need it | `trigger_multiple`s matching the engine's `IsBhopTrigger` (exactly two renames within a second on `OnStartTouch` or `OnTrigger`, the earlier one a name some teleport's filter accepts) | a tagged `trigger_momentum_bhop`, or the renames are on `OnLand` (the tools' older fix) |
| Bhop Block Fix | required for `bhop_`/`kz_` maps | dropping blocks over a teleport (`BhopBlocks.Find`) | `func_bhop` |
| Model Scale Fix | required, maps before version 21 | scaled dynamic props without a collision model | `ScaleType 1` |
| CSM Fix | required for version 21 (CS:GO) maps | the map | it has an `env_cascade_light` |
| Teleport Velocity Mode | review on `surf_` maps, note otherwise | destinations inside `playerclip` brushes (surf cages, jails), which the docs say should keep only downward velocity; bhop maps box their fail destinations in clip too | every teleport to it has a `VelocityMode` |
| Teleport Velocity Mode | note | every other destination | same |
| Landmark Teleports | review | `trigger_teleport`s with a `landmark` | tagged |
| Boost Triggers | review | horizontal `trigger_push`es, `trigger_setspeed`s, `trigger_multiple`s adding horizontal basevelocity (the in-game tool also lists straight-up ones, which can't be exploited), lowering gravity for a moment or renaming the player for a filtered push (`BoostTriggers.Find`) | tagged |
| Gravity Triggers | review | `trigger_gravity` | has a `persist` key (set by `GravityPersistence` for games before CS:GO) |
| Weapon strip | review | `player_weaponstrip`, `game_player_equip` | never |
| logic_timer | note | `logic_timer` | never |
| VScript | review | `logic_script`s, entities with `vscripts` and ones with `RunScriptCode`, `RunScriptFile` or `CallScriptFunction` outputs: Momentum's server has no VScript, so they do nothing | never |
| func_button | note | `func_button` | spawnflag 1 |

Review items are judgement calls the tools can't make for you, so a map that went through the tools still shows the
boosts and gravity triggers the reviewer decided to leave alone; the verdict line says so ("every required fix is in;
still to confirm in game, since they were left unchanged: ..."). Required items decide the exit code of
`MomentumPorter-CLI review <map.bsp>` (1 when one is missing), which is the way to validate a map saved from Lumper after
the in-game review, as is the clipboard button on a Source map in the app's queue (it reviews the file as it is).

`SubmissionSteps.For` turns the review into the **Next steps** list (only there, so the log stays the tools' output;
the tab shows a dot until the selected map's steps have been looked at; the CLI prints them after the report): one step
per pending fix made in Lumper or by porting again, then the entity tools setup and one step per pending in-game tool
(only when there is one), zoning (noting the zone file the
porter wrote for GOKZ and Quake 3 maps), screenshots with `mom_official_screenshot`, the submission form and the review
checklist, each linked to its section of the docs (`DocsLinks`).

## Splitting brush entities

`BrushModelEditor.SplitModel` gives each brush of a brush model its own model with a one node, one leaf collision
tree. The new models share the original's faces and bounds, so each still draws the whole original entity (e.g. with
`showtriggers`). That's fine for triggers, but visible brush entities would need their faces divided up as well.
