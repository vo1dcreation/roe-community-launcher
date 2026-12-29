using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ROECommunityLauncher.Controls;
using Xunit;
using Xunit.Abstractions;

namespace ROECommunityLauncher.Tests;

// Allein laufen lassen: die CPU-Zeit gilt für den ganzen Prozess, die Ressourcen-Assembly ist globaler Zustand.
[CollectionDefinition(nameof(SceneAnimationTests), DisableParallelization = true)]
public class SceneAnimationCollection
{
}

[Collection(nameof(SceneAnimationTests))]
public class SceneAnimationTests
{
    private readonly ITestOutputHelper _output;

    public SceneAnimationTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SceneAndStartBar_Play_Pause_Resume()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { Run(); }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "UI thread did not finish");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private void Run()
    {
        Exception? unhandled = null;
        Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
        {
            unhandled ??= e.Exception;
            e.Handled = true;
        };

        UseLauncherResources();

        var scene = new SceneBackground();
        var bar = new StartBarEdge { Height = 112, VerticalAlignment = VerticalAlignment.Bottom };
        var root = new Grid();
        root.Children.Add(scene);
        root.Children.Add(bar);
        var window = new Window
        {
            Content = root,
            Width = 1440,
            Height = 900,
            Left = -20000,
            Top = -20000,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = false,
            ShowActivated = false,
        };

        try
        {
            window.Show();
            Pump(200);
            var sceneStart = Snapshot(scene);
            var barStart = Snapshot(bar);

            scene.IsPlaying = bar.IsPlaying = true;
            Pump(1500);
            Assert.False(sceneStart.SequenceEqual(Snapshot(scene)), "scene does not move");
            Assert.False(barStart.SequenceEqual(Snapshot(bar)), "start bar light does not move");

            scene.IsPlaying = bar.IsPlaying = false;
            Pump(200);
            var scenePaused = Snapshot(scene);
            var barPaused = Snapshot(bar);
            Pump(500);
            Assert.Equal(scenePaused, Snapshot(scene));
            Assert.Equal(barPaused, Snapshot(bar));

            scene.IsPlaying = bar.IsPlaying = true;
            Pump(1500);
            Assert.False(scenePaused.SequenceEqual(Snapshot(scene)), "scene does not resume");
            Assert.False(barPaused.SequenceEqual(Snapshot(bar)), "start bar light does not resume");

            var playing = CpuTime(5000);
            scene.IsPlaying = bar.IsPlaying = false;
            Pump(200);
            var paused = CpuTime(5000);
            _output.WriteLine($"CPU time in 5 s: playing {playing.TotalMilliseconds:F0} ms, paused {paused.TotalMilliseconds:F0} ms");
        }
        finally { window.Close(); }

        Assert.Null(unhandled);
    }

    /// <summary>
    /// "pack://application:,,,/Assets/…" soll im Testprozess den Launcher treffen. Der öffentliche Setter von
    /// <c>Application.ResourceAssembly</c> wirft, sobald es eine Start-Assembly gibt (testhost), daher per Reflection.
    /// </summary>
    private static void UseLauncherResources()
    {
        var launcher = typeof(SceneBackground).Assembly;
        if (Application.ResourceAssembly == launcher) return;
        SetResourceAssembly(typeof(Application), launcher);
        SetResourceAssembly(typeof(System.Windows.Navigation.BaseUriHelper), launcher);
    }

    private static void SetResourceAssembly(Type type, Assembly assembly)
    {
        var field = type.GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.True(field != null, $"{type.Name}._resourceAssembly not found");
        field!.SetValue(null, assembly);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static TimeSpan CpuTime(int milliseconds)
    {
        using var process = Process.GetCurrentProcess();
        var before = process.TotalProcessorTime;
        Pump(milliseconds);
        process.Refresh();
        return process.TotalProcessorTime - before;
    }

    /// <summary>Alle animierbaren Werte im sichtbaren Baum: Deckkraft, Transformationen, Verlaufs-Verschiebung.</summary>
    private static List<string> Snapshot(DependencyObject node)
    {
        var values = new List<string>();
        Collect(node, values);
        return values;
    }

    private static void Collect(DependencyObject node, List<string> values)
    {
        if (node is UIElement element) values.Add($"{element.Opacity:R} {element.RenderTransform.Value}");
        if (node is Shape { Fill: { } fill }) values.Add($"{fill.Transform.Value}");
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            Collect(VisualTreeHelper.GetChild(node, i), values);
    }
}
