namespace MomentumPorter.Assets.Weapons;

using MomentumPorter.Steam;

/// <summary>
/// A Momentum Mod install, read only: its base scripts and tools. Packs are never written into it.
/// </summary>
public sealed class MomentumInstall
{
    /// <param name="directory">The install folder, or any other that <see cref="FindContentDirectory"/> takes</param>
    public MomentumInstall(string directory)
    {
        if (FindContentDirectory(directory) is not { } content || !File.Exists(Path.Combine(content, "gameinfo.txt")))
            throw new DirectoryNotFoundException($"{directory} isn't a Momentum Mod install (no momentum/gameinfo.txt)");

        GameDirectory = content;
        InstallDirectory = Path.GetDirectoryName(content)!;
    }

    /// <summary>steamapps/common/Momentum Mod (Playtest)</summary>
    public string InstallDirectory { get; }

    /// <summary>The <c>momentum</c> folder, with gameinfo.txt</summary>
    public string GameDirectory { get; }

    public string StudioMdlPath => Path.Combine(InstallDirectory, "bin", "win64", "studiomdl.exe");

    public string DmxConvertPath => Path.Combine(InstallDirectory, "bin", "win64", "dmxconvert.exe");

    /// <summary>
    /// Momentum's content folder (<c>&lt;install&gt;/momentum</c>) from the install folder, the content folder or its
    /// maps folder, or null if the folder doesn't exist.
    /// </summary>
    public static string? FindContentDirectory(string directory)
    {
        string dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory.Trim()));
        string content = Path.Combine(dir, "momentum");
        if (Directory.Exists(content))
            return content;

        if (Path.GetFileName(dir).Equals("maps", StringComparison.OrdinalIgnoreCase))
            return Path.GetDirectoryName(dir);

        return Directory.Exists(dir) ? dir : null;
    }

    /// <summary>
    /// Finds Momentum through Steam (a release install first, then the playtest).
    /// </summary>
    public static MomentumInstall? Find(SteamLocator steam)
    {
        foreach (KnownGame game in new[] { KnownGame.Momentum, KnownGame.MomentumPlaytest })
        {
            foreach (string content in Assets.Vpk.SourceGames.FindContentDirectories(steam, game))
            {
                if (File.Exists(Path.Combine(content, "gameinfo.txt")))
                    return new MomentumInstall(Path.GetDirectoryName(content)!);
            }
        }

        return null;
    }

    /// <summary>
    /// A loose file of the base game (e.g. <c>scripts/weapon_momentum_pistol.txt</c>), or null.
    /// </summary>
    public string? ReadText(string path)
    {
        string file = Path.Combine(GameDirectory, Assets.Vpk.ContentPath.Normalize(path).Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    public string ReadRequiredText(string path)
    {
        return ReadText(path) ?? throw new FileNotFoundException($"Momentum's {path} is missing; verify the game's files", path);
    }
}
