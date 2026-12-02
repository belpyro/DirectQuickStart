using System;
using System.IO;
using System.Linq;
using DirectQuickStart;

internal static class StartupTests
{
    private static void Main()
    {
        var defaults = new StartupOptions();
        Require(!defaults.Enabled && !StartupOptions.IsSaveName(defaults.Save));
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            foreach (var name in new[] { "z sandbox", "belpyro Corp", "Incomplete" })
                Directory.CreateDirectory(Path.Combine(root, name));
            File.WriteAllText(Path.Combine(root, "z sandbox", "persistent.sfs"), "");
            File.WriteAllText(Path.Combine(root, "belpyro Corp", "persistent.sfs"), "");
            var saves = StartupOptions.DiscoverSaves(root);
            Require(saves.SequenceEqual(new[] { "belpyro Corp", "z sandbox" }));
            Require(StartupOptions.CycleSave(saves, "BELPYRO CORP", -1) == "z sandbox");
            Require(StartupOptions.CycleSave(saves, "z sandbox", 1) == "belpyro Corp");
            Require(StartupOptions.CycleSave(saves, "missing", -1) == "z sandbox");
            Require(StartupOptions.CycleSave(new string[0], "missing", 1) == null);
            Require(!StartupOptions.IsSaveName("../belpyro Corp") && !StartupOptions.IsSaveName("x\\y"));
            Require(StartupOptions.ParseDestination("trackingstation") == Destination.TrackingStation);
            Require(StartupOptions.ParseDestination("90") == Destination.SpaceCenter);
            var first = Guid.NewGuid();
            var last = Guid.NewGuid();
            Require(StartupOptions.SelectFlightVessel(0, new[] { first, last }, last) == 0);
            Require(StartupOptions.SelectFlightVessel(-1, new[] { first, last }, last) == 1);
            Require(StartupOptions.SelectFlightVessel(-1, new[] { first, last }, Guid.Empty) == -1);
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("Direct Quick Start: save discovery, destinations and flight fallback checks passed.");
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Startup selection check failed.");
    }
}
