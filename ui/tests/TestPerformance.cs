using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

internal static partial class TestUi
{
    // Informational only. Measure the same synchronous WPF actions on each build,
    // with no preview rendering and no machine-specific pass/fail time limits.
    static double MedianMilliseconds(int passes, Action<int> run)
    {
        for (int i = 0; i < 4; i++) run(i);
        var timer = new Stopwatch();
        var samples = new double[passes];
        for (int i = 0; i < passes; i++)
        {
            timer.Restart();
            run(i);
            timer.Stop();
            samples[i] = timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(samples);
        return samples[passes / 2];
    }

    static void Benchmark(Window window, byte[] original)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, original);
            Invoke(window, "LoadFile", path);
            var fleet = (ListBox)window.FindName("Fleet");
            int total = fleet.Items.Count;
            int[] ids = { Field(fleet.Items[0], "Id") };
            var landing = (ListBox)window.FindName("LandingFilter");
            var transport = (ComboBox)window.FindName("TransportFilter");
            transport.SelectedIndex = 1;
            double filter = MedianMilliseconds(101, i => landing.SelectedIndex = 1 + i % 3);
            Click((Button)window.FindName("ClearFiltersButton"));
            Check(fleet.Items.Count == total, "Benchmark filter reset");
            double marks = MedianMilliseconds(31, i => {
                Check((bool)Invoke(window, "SaveMarks", ids, i % 2 == 0, null, null), "Benchmark mark failed");
            });
            Check(File.ReadAllBytes(path).SequenceEqual(original), "Editing metadata changed the CSV");
            Console.WriteLine("{0} ships. Median combined filter change {1:F3} ms, save favorite {2:F3} ms.", total, filter, marks);
        }
        finally
        {
            foreach (string suffix in new[] { "", ".kcs.xml", ".kcs.history", ".bak" }) File.Delete(path + suffix);
        }
    }
}
