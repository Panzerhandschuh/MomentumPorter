namespace MomentumPorter.Assets.Weapons;

using System.Globalization;
using MomentumPorter.Assets.Vpk;

/// <summary>
/// What a weapon should play for a sound, or why it can't.
/// </summary>
/// <param name="Entry">The new definition of the weapon's entry, or null when there's none or Momentum's already is it</param>
public sealed record ResolvedSound(KeyValuesNode? Entry, string? Problem = null);

/// <summary>
/// Works out how the pack redefines Momentum's soundscript entries for a ported weapon, and which entries of the
/// source game its animations need. Momentum only loads the soundscripts in its manifest, and a name defined twice
/// keeps its first definition, so an entry of the source game can be missing (CS:GO, or HL2/TF2 entries Momentum didn't
/// copy) or hidden by a Momentum entry of the same name (Momentum's <c>Weapon_Pistol.Single</c> hides HL2's and TF2's).
/// </summary>
public sealed class WeaponSoundResolver
{
    // Soundscript keys kept when copying an entry; operator stacks and the like are specific to the source engine branch
    private static readonly string[] CopiedKeys = ["channel", "volume", "pitch", "soundlevel", "CompatibilityAttenuation", "attenuation", "wave", "rndwave"];

    // Quake 3 plays a sound ahead of the player at half the level of their own shots; Source at 70% of it
    private const string Quake3ExplosionVolume = "0.7";

    // Quake 3 skips a sound the world is already playing this many of
    private const int Quake3MaxExplosions = 5;

    private readonly SoundscriptLibrary _momentum;
    private readonly SoundscriptLibrary _sourceGame;
    private readonly CatalogGame _game;
    private readonly Func<string, bool> _soundFileExists;
    private readonly Dictionary<string, KeyValuesNode> _added = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _played = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="momentum">What Momentum loads (<see cref="SoundscriptLibrary.LoadMomentum"/>)</param>
    /// <param name="sourceGame">The source game's own soundscripts</param>
    /// <param name="soundFileExists">Whether a game path (sound/...) exists where Momentum can load it</param>
    public WeaponSoundResolver(SoundscriptLibrary momentum, SoundscriptLibrary sourceGame, CatalogGame game, Func<string, bool> soundFileExists)
    {
        _momentum = momentum;
        _sourceGame = sourceGame;
        _game = game;
        _soundFileExists = soundFileExists;
    }

    /// <summary>The source game's entries the pack has to define, in the order they were added.</summary>
    public IReadOnlyCollection<KeyValuesNode> AddedEntries => _added.Values;

    /// <summary>
    /// Defines a Momentum entry as one of the source game's.
    /// </summary>
    /// <param name="name">The source game's entry</param>
    /// <param name="slotEntry">The entry Momentum plays, which gets the sound</param>
    public ResolvedSound Resolve(string name, string slotEntry)
    {
        _played.Add(name);
        SoundEntry? loaded = _momentum.Find(name);
        SoundEntry? original = _sourceGame.Find(name);
        if (loaded is not null && (original is null || IsGamesOwn(loaded) || SameWaves(loaded, original)))
            return new ResolvedSound(name.Equals(slotEntry, StringComparison.OrdinalIgnoreCase) ? null : loaded.Node.Clone(slotEntry));

        return original is null
            ? new ResolvedSound(null, $"no soundscript entry {name} in {_game.Name}'s soundscripts or Momentum's")
            : CopyPlayable(original, slotEntry);
    }

    /// <summary>
    /// Copies the source game's entries starting with a prefix (e.g. <c>Weapon_AK47.</c>) that Momentum doesn't load,
    /// so the view model's animation events (reload, deploy sounds) play. Entries a Momentum entry hides can't be
    /// renamed, since the model names them; those are returned.
    /// </summary>
    public IReadOnlyList<string> AddByPrefix(string prefix)
    {
        var hidden = new List<string>();
        foreach (SoundEntry entry in _sourceGame.Entries.Where(x => x.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            SoundEntry? loaded = _momentum.Find(entry.Name);
            if (loaded is not null)
            {
                // Entries the weapon plays itself (its shot) go in Momentum's own entries
                if (!IsGamesOwn(loaded) && !SameWaves(loaded, entry) && !_played.Contains(entry.Name))
                    hidden.Add(entry.Name);
            }
            else if (CopyPlayable(entry, entry.Name).Entry is { } copy)
            {
                _added[entry.Name] = copy;
            }
        }

        return hidden;
    }

    private ResolvedSound CopyPlayable(SoundEntry original, string name)
    {
        KeyValuesNode copy = Copy(original.Node, name);
        string? missing = SoundscriptLibrary.GetWaves(copy).Select(ContentPath.SoundFile).FirstOrDefault(x => !_soundFileExists(x));
        return missing is null ? new ResolvedSound(copy) : new ResolvedSound(null, $"{original.Name} plays {missing}, which isn't in {_game.Name}'s files");
    }

    /// <summary>
    /// Makes an entry that plays one of the waves (game paths under sound/, already in the pack) at random.
    /// </summary>
    /// <param name="role">The weapon sound it's for (single_shot, explosion, ...), which picks the channel and level</param>
    public KeyValuesNode FromWaves(string name, string role, IReadOnlyList<string> waves)
    {
        bool quake3Explosion = role == "explosion" && SourceGames.Find(_game.Id)?.Engine == ContentEngine.Quake3;
        var entry = new KeyValuesNode(name);
        entry.Set("channel", role switch
        {
            "single_shot" or "charged_shot" => "CHAN_WEAPON",
            "explosion" or "fizzle" or "fizzle_alt" or "bounce" => "CHAN_STATIC",
            "trail" => "CHAN_STREAM",
            _ => "CHAN_ITEM",
        });
        entry.Set("volume", quake3Explosion ? Quake3ExplosionVolume : "1.0");
        // Explosions happen away from the player, so they need distance falloff. Momentum's own use SNDLVL_GUNFIRE
        // (140 dB), which Source plays at full volume for tens of thousands of units, so every explosion sounds like
        // it went off at the player. Quake-engine games fade their sounds out linearly, to silence at ~1300 units
        // (two thirds at 500, a quarter at 1000); 80 dB is the Source level closest to that (full volume to ~360
        // units, 72% at 500, 36% at 1000, 27% at 1300).
        entry.Set("soundlevel", role switch
        {
            "single_shot" or "charged_shot" => "SNDLVL_GUNFIRE",
            "explosion" => "SNDLVL_80dB",
            _ => "SNDLVL_NORM",
        });
        entry.Set("pitch", "PITCH_NORM");
        var relative = waves.Select(x => ")" + ContentPath.Normalize(x)["sound/".Length..]).ToList();
        if (relative.Count == 1)
        {
            entry.Set("wave", relative[0]);
        }
        else
        {
            KeyValuesNode random = entry.GetOrAddBlock("rndwave");
            foreach (string wave in relative)
                random.Children.Add(new KeyValuesNode("wave", wave));
        }

        if (quake3Explosion)
            SkipStartAtLimit(entry, Quake3MaxExplosions);

        return entry;
    }

    /// <summary>
    /// Makes the engine skip an entry while <paramref name="limit"/> of it are playing, from any entity.
    /// </summary>
    private static void SkipStartAtLimit(KeyValuesNode entry, int limit)
    {
        entry.Set("soundentry_version", "2");
        KeyValuesNode stack = entry.GetOrAddBlock("operator_stacks").GetOrAddBlock("start_stack");

        KeyValuesNode playing = stack.GetOrAddBlock("playing");
        playing.Set("operator", "sys_stop_entries");
        playing.Set("match_entry", entry.Key);
        // Only counts: the engine has 256 channels, so nothing is stopped
        playing.Set("input_max_entries", "256");

        KeyValuesNode atLimit = stack.GetOrAddBlock("at_limit");
        atLimit.Set("operator", "math_float");
        atLimit.Set("apply", "greater_than_or_equal");
        atLimit.Set("input1", "@playing.output_entries_matching");
        atLimit.Set("input2", limit.ToString(CultureInfo.InvariantCulture));

        KeyValuesNode skip = stack.GetOrAddBlock("skip");
        skip.Set("operator", "sys_output");
        skip.Set("output", "block_start");
        skip.Set("input_float", "@at_limit.output");
    }

    // An entry from Momentum's copy of the game's soundscript is the game's own (e.g. Weapon_AK47.Single from game_sounds_weapons_css.txt)
    private bool IsGamesOwn(SoundEntry loaded) => _game.MomentumSoundscripts.Contains(loaded.File, StringComparer.OrdinalIgnoreCase);

    private static bool SameWaves(SoundEntry a, SoundEntry b)
    {
        static IEnumerable<string> Files(SoundEntry entry) => entry.Waves.Select(ContentPath.SoundFile).Order(StringComparer.OrdinalIgnoreCase);
        return Files(a).SequenceEqual(Files(b), StringComparer.OrdinalIgnoreCase);
    }

    private static KeyValuesNode Copy(KeyValuesNode original, string name)
    {
        var copy = new KeyValuesNode(name);
        foreach (KeyValuesNode child in original.Children.Where(x => CopiedKeys.Contains(x.Key, StringComparer.OrdinalIgnoreCase)))
            copy.Children.Add(child.Clone());

        foreach (KeyValuesNode wave in copy.Children.SelectMany(x => x.IsBlock ? x.Children : [x]).Where(x => x.Key.Equals("wave", StringComparison.OrdinalIgnoreCase) && !x.IsBlock))
            wave.Value = NormalizeWave(wave.Value!);

        return copy;
    }

    // CS:GO's ` and ~ wave prefixes aren't understood by every branch; the others are Source 2013's
    private static string NormalizeWave(string wave) => wave.TrimStart('`', '~');
}
