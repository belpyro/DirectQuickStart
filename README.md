# Direct Quick Start for KSP 1.12.5

On first installation, automatic startup is disabled and no save is selected.
Choose a career on the loading screen and enable Auto-start for future launches.
A full-width panel at the bottom of the loading screen contains Auto-start and
the destination scene selector. The save selector is above it on the left.
The Save list button opens a list whose width adapts to the save names.
Escape closes the open list or sends the current launch to the main menu.
Settings are stored in `GameData/DirectQuickStart/PluginData/settings.cfg`.

After focus is restored, the resolution changes, or Unity reports a display
change, the mod reapplies the scale of the stock KSP UI layers using the current
game settings. The application launcher scale also includes `UI_SCALE_APPS`.

The Main Menu initializes behind the loading screen. The transition starts after
the stock readiness signal, without a countdown. This preserves startup of
`Kopernicus.RuntimeUtility` and loading of the `RP0.EntryCostStorage` part cost
table. If the check fails, the normal menu is shown. RP-1 and Kopernicus require
no additional patches.

The VAB, SPH, Tracking Station and last vessel are opened through the Space Center
so RP-1 can load launch-complex data. When Flight is selected, the saved active
vessel is tried first. If unavailable, the vessel identifier saved by the old
QuickStart is used if that vessel still exists. If neither is available, the
Space Center opens.

The old QuickStart may remain installed. Direct Quick Start disables its
automatic transitions in memory and preserves its scenario for older saves.
Remove `GameData/DirectQuickStart` to restore the previous behavior.

Build and test:

```sh
python3 build.py --ksp-root /path/to/KSP
```

## Release packages and CKAN metadata

`release.json` defines version 1.2.1, KSP 1.12.5 compatibility, dependencies
and the exact list of packaged files. A successful build automatically runs
`scripts/package.py`. Its outputs are:

- `dist/DirectQuickStart-1.2.1.zip`
- `dist/DirectQuickStart-1.2.1.zip.sha256`
- `dist/DirectQuickStart-1.2.1.ckan`
- `dist/DirectQuickStart.version`

CKAN installs only `GameData/DirectQuickStart` from the ZIP. It contains this mod's DLLs,
resources, version file, README and MIT license. Game and third-party mod
libraries, working settings, saves and backups are excluded.
`NetKAN/DirectQuickStart.netkan` is prepared for GitHub Releases; its presence alone
does not add the mod to the public CKAN catalog. Metadata URLs use the
`v1.2.1` release tag and are available once that release is published.

After changing `release.json`, synchronize source metadata before building:

```sh
python3 scripts/package.py --sync-metadata
```

The working `PluginData/settings.cfg` is excluded so CKAN updates do not replace
user settings. For manual configuration, copy `PluginData/settings.example.cfg`
to `PluginData/settings.cfg` and edit the copy.

## CI/CD

`.github/workflows/ci.yml` runs on pushes, pull requests and manual workflow
runs. It uses GitHub-hosted Ubuntu 24.04, Python 3.12 and Mono/.NET Framework
4.8 references. Official Actions are pinned to verified commit SHAs. Public KSP
API archives, mod dependencies and CKAN schemas are pinned by SHA-256 in `ci.json`.
No private game DLLs or personal access token are required for the build.

To run the same pipeline locally, install Mono (`mcs`, `mono`, `monodis`) and run:

```sh
python3 -m pip install -r requirements-ci.txt
python3 scripts/ci.py check
```

The pipeline recreates `dist/`, runs checks that do not require a live game,
validates metadata and ZIP contents, and writes `dist/ci-report.json`. The report
separately lists integration checks that require real KSP/Unity. The Actions
artifact contains the ZIP, SHA-256 file, `.ckan`, `.version` and report.

To release, update `release.json` and assembly versions, synchronize metadata
with `python3 scripts/package.py --sync-metadata`, commit the changes and push
a matching `vX.Y.Z` tag. The tag must exactly match the manifest version.
Publication requires a successful build triggered by a tag push to this mod's
`belpyro` repository; PRs, forks and manual checks do not publish releases.
A draft is created first, all uploaded file hashes are checked, and only then
is the release made public. Retries may repair a draft but never replace files
in an existing public release.
