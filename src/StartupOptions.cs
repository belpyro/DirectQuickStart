using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DirectQuickStart
{
    internal enum Destination { SpaceCenter, Vab, Sph, TrackingStation, Flight }

    internal sealed class StartupOptions
    {
        internal bool Enabled = false;
        internal string Save = "";
        internal Destination Destination = Destination.SpaceCenter;

        internal static bool IsSaveName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            name.IndexOfAny(new[] { '/', '\\', ':', '\0', '\r', '\n' }) < 0 &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        internal static string[] DiscoverSaves(string root) =>
            Directory.Exists(root)
                ? Directory.EnumerateDirectories(root)
                    .Where(path => File.Exists(Path.Combine(path, "persistent.sfs")))
                    .Select(Path.GetFileName)
                    .Where(IsSaveName)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : new string[0];

        internal static string CycleSave(IReadOnlyList<string> saves, string current, int direction)
        {
            if (saves.Count == 0) return null;
            for (var i = 0; i < saves.Count; ++i)
                if (string.Equals(saves[i], current, StringComparison.OrdinalIgnoreCase))
                    return saves[(i + (direction < 0 ? saves.Count - 1 : 1)) % saves.Count];
            return saves[direction < 0 ? saves.Count - 1 : 0];
        }

        internal static Destination ParseDestination(string value) =>
            Enum.TryParse(value, true, out Destination destination) && Enum.IsDefined(typeof(Destination), destination)
                ? destination
                : Destination.SpaceCenter;

        internal static int SelectFlightVessel(int active, IReadOnlyList<Guid> vessels, Guid previous)
        {
            if (active >= 0 && active < vessels.Count && vessels[active] != Guid.Empty) return active;
            if (previous != Guid.Empty)
                for (var index = 0; index < vessels.Count; ++index)
                    if (vessels[index] == previous) return index;
            return -1;
        }
    }
}
