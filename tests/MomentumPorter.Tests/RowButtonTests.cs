namespace MomentumPorter.Tests;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MomentumPorter.Assets.Weapons;
using MomentumPorter.UI.Services;
using MomentumPorter.UI.ViewModels.Pages;
using MomentumPorter.UI.ViewModels.Shared;
using MomentumPorter.UI.Views.Pages;
using Xunit;

/// <summary>
/// The Maps and Weapons lists' own convert buttons, clicked headless. Set MOMENTUMPORTER_SCREENSHOTS to a folder to
/// save what they look like.
/// </summary>
public class RowButtonTests
{
    [AvaloniaFact]
    public async Task AMapsPlayButtonPortsOnlyThatMap()
    {
        using var temp = new TempFolder();
        SettingsService settings = SettingsService.Load(temp.Combine("settings.json"));
        settings.Settings.MomentumDirectory = temp.CreateMomentumInstall();
        var page = new MapsPageViewModel(settings, null!, new JobRunnerService(), a => Dispatcher.UIThread.Post(a));
        foreach (string name in new[] { "kz_a.bsp", "kz_b.bsp" })
            File.WriteAllBytes(temp.Combine(name), [.. "VBSP"u8, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        page.AddFiles([temp.Combine("kz_a.bsp"), temp.Combine("kz_b.bsp")]);
        Window window = Show(new MapsPageView { DataContext = page });
        Save(window, "maps");

        Click(window, Row(window, page.Queue[1]).GetVisualDescendants().OfType<Button>().Single(x => x.Command == page.RunItemCommand));
        await WaitUntil(() => page.Queue[1].IsFinished && !page.Runner.IsRunning);

        Settle();
        Save(window, "maps_finished");
        Assert.Equal(QueueStatus.Queued, page.Queue[0].Status);
        window.Close();
    }

    [AvaloniaFact]
    public async Task AWeaponsPlayButtonShowsOnHoverAndBuildsThatWeapon()
    {
        using var temp = new TempFolder();
        SettingsService settings = SettingsService.Load(temp.Combine("settings.json"));
        settings.Settings.MomentumDirectory = temp.CreateMomentumInstall();
        string cstrike = temp.Combine("css", "cstrike");
        Directory.CreateDirectory(cstrike);
        File.WriteAllText(Path.Combine(cstrike, "cstrike_pak_dir.vpk"), "");
        settings.Settings.SetGameDirectory("css", cstrike);
        var page = new WeaponsPageViewModel(settings, new JobRunnerService(), a => Dispatcher.UIThread.Post(a));
        await page.FindGamesAsync();
        Window window = Show(new WeaponsPageView { DataContext = page });
        Assert.Null(page.SelectedGameMissing);

        CatalogWeapon usp = page.Weapons.Single(x => x.Id == "usp");
        Assert.NotEqual(usp, page.SelectedWeapon);
        Assert.Equal(1, Row(window, page.SelectedWeapon!).GetVisualDescendants().OfType<Button>().Single().Opacity);
        Button button = Row(window, usp).GetVisualDescendants().OfType<Button>().Single();
        Assert.Equal(0, button.Opacity);
        window.MouseMove(Centre(window, button));
        Settle();
        Assert.Equal(1, button.Opacity);
        Save(window, "weapons");

        Click(window, button);
        await WaitUntil(() => page.Builds.Count > 0 && !page.Runner.IsRunning);

        WeaponPackOptions options = Assert.Single(page.Builds).Options!;
        Assert.Equal("usp", options.Weapon);
        Assert.Equal("pistol", options.Slot);
        Assert.Equal("surf", options.GameModes);
        window.Close();
    }

    private static Window Show(Control page)
    {
        var window = new Window { Content = page, Width = 1200, Height = 800 };
        window.Show();
        Settle();
        return window;
    }

    private static ListBoxItem Row(Window window, object item) => window.GetVisualDescendants().OfType<ListBoxItem>().Single(x => x.DataContext == item);

    private static Point Centre(Window window, Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Click(Window window, Button button)
    {
        Point point = Centre(window, button);
        window.MouseMove(point);
        Settle();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle();
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 400 && !condition(); i++)
            await Task.Delay(25);

        Assert.True(condition());
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MOMENTUMPORTER_SCREENSHOTS") is not { Length: > 0 } folder)
            return;

        Directory.CreateDirectory(folder);
        window.CaptureRenderedFrame()?.Save(Path.Combine(folder, $"row_buttons_{name}.png"));
    }
}
