using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

[assembly: AssemblyTitle("Direct Quick Start")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: KSPAssembly("DirectQuickStart", 1, 2, 1)]

namespace DirectQuickStart
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class LoadingPanel : MonoBehaviour
    {
        private const string Log = "[DirectQuickStart] ";
        private const string SaveFile = "persistent";
        private static readonly string[] Destinations =
        {
            "Space Center", "VAB", "SPH", "Tracking Station", "Last Vessel"
        };

        private static readonly string[] SceneLabels = { "KSC", "VAB", "SPH", "Tracking Station", "Flight" };
        private const float FooterPadding = 8;
        private const float FooterGap = 12;
        private const float FooterRowHeight = 26;
        private static readonly GUIContent AutoStartLabel = new GUIContent("Auto-start");

        private StartupOptions options;
        private string[] saves;
        private string settingsPath, savesRoot, message;
        private string selectedSave;
        private Destination selectedDestination;
        private Vector2 savesScroll;
        private GUIStyle overlayTitle, overlayText, saveLabel, saveOption, autoStartStyle, radioLabel;
        private GUIContent[] selectedScenes, unselectedScenes;
        private float[] footerWidths;
        private GUISkin loadingSkin;
        private bool savePicker, skipOnce, cover, started, loadingSave, inCenter, finished;
        private float menuEnteredAt, destinationEnteredAt;
        private Type kopernicusRuntime;
        private bool hasKopernicus, hasRp1;
        private FieldInfo rp1EntryCosts;
        private static readonly FieldInfo ExpansionLoadError = typeof(MainMenu)
            .GetField("expansionLoadErrorDisplayed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            var root = KSPUtil.ApplicationRootPath;
            settingsPath = Path.Combine(root, "GameData", "DirectQuickStart", "PluginData", "settings.cfg");
            savesRoot = Path.Combine(root, "saves");
            options = ReadSettings();
            saves = ReadSaveList();
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            var kopernicus = assemblies.FirstOrDefault(a => a.GetName().Name == "Kopernicus");
            var rp1 = assemblies.FirstOrDefault(a => a.GetName().Name == "RP0");
            hasKopernicus = kopernicus != null;
            hasRp1 = rp1 != null;
            kopernicusRuntime = kopernicus?.GetType("Kopernicus.RuntimeUtility.RuntimeUtility");
            rp1EntryCosts = rp1?.GetType("RP0.EntryCostStorage")
                ?.GetField("originalEntryCosts", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            // Preserve QuickStart's saved scenario type and disable its competing startup handlers.
            var legacy = assemblies.FirstOrDefault(a => a.GetName().Name == "QuickStart");
            var legacyEnded = legacy?.GetType("QuickStart.QLoading")
                ?.GetField("Ended", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (legacy != null && legacyEnded?.FieldType != typeof(bool))
            {
                options.Enabled = false;
                Debug.LogWarning(Log + "Legacy QuickStart startup guard is unavailable; leaving startup to KSP.");
                Destroy(gameObject);
                return;
            }
            legacyEnded?.SetValue(null, true);
            GameEvents.onLevelWasLoadedGUIReady.Add(SceneReady);
            Debug.Log(Log + "Enabled=" + options.Enabled + "; save='" + options.Save + "'; destination=" + options.Destination + ".");
        }

        private void OnDestroy() => GameEvents.onLevelWasLoadedGUIReady.Remove(SceneReady);

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (cover && !loadingSave) ReturnToMenu("Auto-start canceled.");
                else if (!started)
                {
                    if (savePicker) savePicker = false;
                    else skipOnce = !skipOnce;
                }
            }
            if (!started && HighLogic.LoadedScene == GameScenes.MAINMENU)
                BeginHiddenMenu();
            if (cover && !loadingSave && HighLogic.LoadedScene == GameScenes.MAINMENU &&
                Time.realtimeSinceStartup - menuEnteredAt > 30)
                ReturnToMenu("KSP did not report that the main menu was ready.");
            if (inCenter && Time.realtimeSinceStartup - destinationEnteredAt > 30)
            {
                Debug.LogWarning(Log + "Destination did not become ready; restoring normal UI.");
                Finish();
            }
        }

        private void BeginHiddenMenu()
        {
            started = true;
            selectedSave = options.Save;
            selectedDestination = options.Destination;
            if (!options.Enabled || skipOnce || !HasSelectedSave())
            {
                if (options.Enabled && !skipOnce) Debug.LogWarning(Log + "Selected save has no persistent.sfs: " + selectedSave);
                Finish();
                return;
            }
            cover = true;
            menuEnteredAt = Time.realtimeSinceStartup;
        }

        private void SceneReady(GameScenes scene)
        {
            if (finished) return;
            if (scene == GameScenes.MAINMENU && !loadingSave)
            {
                if (!started) BeginHiddenMenu();
                if (!finished) StartCoroutine(OpenWhenReady());
                return;
            }
            if (!loadingSave) return;
            if (scene == GameScenes.SPACECENTER && !inCenter)
            {
                UiScaleRecovery.Restore();
                inCenter = true;
                if (selectedDestination == Destination.SpaceCenter) Complete(scene);
                else
                {
                    destinationEnteredAt = Time.realtimeSinceStartup;
                    StartCoroutine(OpenDestination());
                }
            }
            else if (inCenter && scene == SceneFor(selectedDestination)) Complete(scene);
        }

        private IEnumerator OpenWhenReady()
        {
            // Resume after the stock event and its subscribers. Main-menu-only Awake,
            // Start and Update callbacks have had an opportunity to run by then.
            yield return null;
            if (!cover || finished || HighLogic.LoadedScene != GameScenes.MAINMENU) yield break;
            if (ExpansionLoadError?.GetValue(null) is bool expansionFailed && expansionFailed)
            {
                ReturnToMenu("KSP reported an expansion load error.");
                yield break;
            }
            if (hasKopernicus && (kopernicusRuntime == null || FindObjectOfType(kopernicusRuntime) == null ||
                FlightGlobals.GetHomeBody() == null))
            {
                ReturnToMenu("The Kopernicus planetary system is not ready.");
                yield break;
            }
            if (hasRp1 && (!(rp1EntryCosts?.GetValue(null) is IDictionary costs) || costs.Count == 0))
            {
                ReturnToMenu("RP-1 did not load its part entry costs.");
                yield break;
            }

            loadingSave = true;
            try
            {
                var node = GamePersistence.LoadSFSFile(SaveFile, selectedSave);
                if (node == null)
                {
                    ReturnToMenu("Could not read " + selectedSave + ".");
                    yield break;
                }
                Debug.Log(Log + "Opening '" + selectedSave + "' to " + selectedDestination +
                    "; Kopernicus=" + hasKopernicus + "; RP-1=" + hasRp1 + ".");
                // Keep KSP's upgrade checks, but reveal stock dialogs if they need user input.
                var callbackRan = false;
                KSPUpgradePipeline.Process(node, selectedSave, SaveUpgradePipeline.LoadContext.SFS, upgraded =>
                {
                    callbackRan = true;
                    if (finished) return;
                    try { StartSave(upgraded); }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        ReturnToMenu("Could not open the save. See KSP.log.");
                    }
                }, (_, __) =>
                {
                    callbackRan = true;
                    ReturnToMenu("Load this save from the main menu.");
                });
                if (!callbackRan)
                {
                    cover = false;
                    Debug.LogWarning(Log + "Waiting for the stock save upgrade dialog.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                ReturnToMenu("Auto-start failed. See KSP.log.");
            }
        }

        private void StartSave(ConfigNode node)
        {
            var oldGame = HighLogic.CurrentGame;
            var oldFolder = HighLogic.SaveFolder;
            try
            {
                var game = GamePersistence.LoadGameCfg(node, selectedSave, true, false);
                if (game == null || !game.IsResumable())
                {
                    ReturnToMenu("KSP could not resume the save.");
                    return;
                }
                HighLogic.SaveFolder = selectedSave;
                HighLogic.CurrentGame = game;
                GamePersistence.UpdateScenarioModules(game);
                GameEvents.onGameStatePostLoad.Fire(node);
                game.startScene = GameScenes.SPACECENTER;
                game.Start();
            }
            catch
            {
                if (HighLogic.LoadedScene == GameScenes.MAINMENU)
                {
                    HighLogic.CurrentGame = oldGame;
                    HighLogic.SaveFolder = oldFolder;
                }
                throw;
            }
        }

        private IEnumerator OpenDestination()
        {
            // RP-1 creates its KSC scenario and assigns the active launch site there.
            yield return null;
            if (finished || HighLogic.LoadedScene != GameScenes.SPACECENTER) yield break;
            try
            {
                var game = HighLogic.CurrentGame;
                switch (selectedDestination)
                {
                    case Destination.Vab:
                    case Destination.Sph:
                        if (selectedDestination == Destination.Vab)
                            EnterFacility(FindObjectOfType<VehicleAssemblyBuilding>());
                        else
                            EnterFacility(FindObjectOfType<SpacePlaneHangarBuilding>());
                        break;
                    case Destination.TrackingStation:
                        EnterFacility(FindObjectOfType<TrackingStationBuilding>());
                        break;
                    case Destination.Flight:
                        var state = game.flightState;
                        var legacy = game.scenarios.FirstOrDefault(s => s.moduleName == "QuickStart_Persistent");
                        Guid.TryParse(legacy?.GetData()?.GetValue("vesselID"), out var previous);
                        var index = StartupOptions.SelectFlightVessel(state.activeVesselIdx,
                            state.protoVessels.Select(v => v?.vesselID ?? Guid.Empty).ToArray(), previous);
                        if (index >= 0) FlightDriver.StartAndFocusVessel(game, index);
                        else
                        {
                            Debug.LogWarning(Log + "No saved active vessel; remaining at the Space Center.");
                            Complete(GameScenes.SPACECENTER);
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Finish();
            }
        }

        private void EnterFacility(SpaceCenterBuilding facility)
        {
            // Use the normal facility action, including career locks and RP-1 patches.
            cover = false;
            if (facility != null) facility.EnterBuilding();
            else
            {
                Debug.LogWarning(Log + "Requested facility is unavailable; remaining at the Space Center.");
                Complete(GameScenes.SPACECENTER);
            }
        }

        private static GameScenes SceneFor(Destination destination)
        {
            switch (destination)
            {
                case Destination.Vab:
                case Destination.Sph: return GameScenes.EDITOR;
                case Destination.TrackingStation: return GameScenes.TRACKSTATION;
                case Destination.Flight: return GameScenes.FLIGHT;
                default: return GameScenes.SPACECENTER;
            }
        }

        private bool HasSelectedSave() => StartupOptions.IsSaveName(selectedSave) &&
            File.Exists(Path.Combine(savesRoot, selectedSave, SaveFile + ".sfs"));

        private void Complete(GameScenes scene)
        {
            Debug.Log(Log + "Startup complete: " + HighLogic.SaveFolder + " / " + scene + ".");
            Finish();
        }

        private void ReturnToMenu(string reason)
        {
            Debug.LogWarning(Log + reason);
            Finish();
        }

        private void Finish()
        {
            cover = false;
            finished = true;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (finished) return;
            if (!started && HighLogic.LoadedScene == GameScenes.MAINMENU) BeginHiddenMenu();
            var oldDepth = GUI.depth;
            GUI.depth = -10000;
            if (cover)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    var old = GUI.color;
                    GUI.color = new Color(.035f, .05f, .065f);
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                    GUI.color = old;
                }
                var oldMatrix = GUI.matrix;
                var uiScale = Mathf.Clamp(GameSettings.UI_SCALE, .5f, 2.5f);
                var width = Screen.width / uiScale;
                var height = Screen.height / uiScale;
                GUI.matrix = oldMatrix * Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
                if (overlayTitle == null)
                {
                    overlayTitle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 24, fontStyle = FontStyle.Bold };
                    overlayText = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15 };
                }
                GUI.Label(new Rect(0, height * .45f, width, 42), "Loading · " + selectedSave, overlayTitle);
                GUI.Label(new Rect(0, height * .45f + 44, width, 30),
                    Destinations[(int)selectedDestination] + (loadingSave ? "" : " · Esc to open the main menu"), overlayText);
                GUI.matrix = oldMatrix;
            }
            else if (!started && HighLogic.LoadedScene == GameScenes.LOADING)
            {
                DrawLoadingControls();
            }
            GUI.depth = oldDepth;
        }

        private void DrawLoadingControls()
        {
            var oldSkin = GUI.skin;
            var oldMatrix = GUI.matrix;
            var uiScale = Mathf.Clamp(GameSettings.UI_SCALE, .5f, 2.5f);
            GUI.matrix = oldMatrix * Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
            if (HighLogic.Skin != null) GUI.skin = HighLogic.Skin;
            try
            {
                if (saveLabel == null || loadingSkin != GUI.skin)
                {
                    loadingSkin = GUI.skin;
                    saveLabel = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        clipping = TextClipping.Clip,
                        wordWrap = false
                    };
                    saveOption = new GUIStyle(GUI.skin.button) { clipping = TextClipping.Clip, wordWrap = false };
                    MeasureFooterControls();
                }

                const float margin = 10;
                const float gap = 6;
                var availableWidth = Screen.width / uiScale - 2 * margin;
                var width = Screen.width / uiScale;
                var innerWidth = Mathf.Max(1, width - 2 * FooterPadding);
                var rows = 0;
                for (var start = 0; start < footerWidths.Length; ++rows)
                    start = EndOfFooterRow(start, innerWidth, out _);
                var footerHeight = rows * FooterRowHeight + FooterPadding;
                var footer = new Rect(0, Screen.height / uiScale - footerHeight, width, footerHeight);
                DrawSceneControls(footer, innerWidth);

                var name = saves.Length == 0 ? "No saves found" : options.Save;
                var nameWidth = saveLabel.CalcSize(new GUIContent(name)).x;
                var listButtonWidth = GUI.skin.button.CalcSize(new GUIContent("Save list")).x + 8;
                var pickerWidth = Mathf.Min(availableWidth, Mathf.Ceil(nameWidth + listButtonWidth + 100));
                var picker = new Rect(footer.x, footer.y - 34 - gap, pickerWidth, 34);
                DrawSavePicker(picker, name, listButtonWidth);
                if (savePicker) DrawSaveList(picker, availableWidth);
                else if (skipOnce || message != null)
                    GUI.Label(new Rect(picker.x, picker.y - 26, availableWidth, 24),
                        message ?? "This launch: main menu · Esc to undo");
            }
            finally
            {
                GUI.skin = oldSkin;
                GUI.matrix = oldMatrix;
            }
        }

        private void DrawSavePicker(Rect rect, string name, float listButtonWidth)
        {
            GUILayout.BeginArea(rect, GUI.skin.box);
            GUILayout.BeginHorizontal();
            var wasEnabled = GUI.enabled;
            var canCycle = saves.Length > 1 ||
                (saves.Length == 1 && !string.Equals(saves[0], options.Save, StringComparison.OrdinalIgnoreCase));
            GUI.enabled = wasEnabled && canCycle;
            if (GUILayout.Button("◄", GUILayout.Width(28))) CycleSave(-1);
            GUI.enabled = wasEnabled;
            GUILayout.Label(new GUIContent(name, name), saveLabel, GUILayout.ExpandWidth(true), GUILayout.MinWidth(0));
            GUI.enabled = wasEnabled && canCycle;
            if (GUILayout.Button("►", GUILayout.Width(28))) CycleSave(1);
            GUI.enabled = wasEnabled && saves.Length > 0;
            if (GUILayout.Button("Save list", GUILayout.Width(listButtonWidth))) savePicker = !savePicker;
            GUI.enabled = wasEnabled;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void MeasureFooterControls()
        {
            autoStartStyle = new GUIStyle(GUI.skin.toggle)
            {
                alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip
            };
            radioLabel = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip
            };
            selectedScenes = new GUIContent[SceneLabels.Length];
            unselectedScenes = new GUIContent[SceneLabels.Length];
            footerWidths = new float[SceneLabels.Length + 1];
            footerWidths[0] = Mathf.Ceil(autoStartStyle.CalcSize(AutoStartLabel).x);
            for (var i = 0; i < SceneLabels.Length; ++i)
            {
                selectedScenes[i] = new GUIContent("● " + SceneLabels[i], Destinations[i]);
                unselectedScenes[i] = new GUIContent("○ " + SceneLabels[i], Destinations[i]);
                footerWidths[i + 1] = Mathf.Ceil(Mathf.Max(radioLabel.CalcSize(selectedScenes[i]).x,
                    radioLabel.CalcSize(unselectedScenes[i]).x));
            }
        }

        private int EndOfFooterRow(int start, float availableWidth, out float usedWidth)
        {
            var end = start + 1;
            usedWidth = Mathf.Min(availableWidth, footerWidths[start]);
            while (end < footerWidths.Length && usedWidth + FooterGap + footerWidths[end] <= availableWidth)
            {
                usedWidth += FooterGap + footerWidths[end];
                ++end;
            }
            return end;
        }

        private void DrawSceneControls(Rect footer, float innerWidth)
        {
            GUI.Box(footer, GUIContent.none, GUI.skin.box);
            var wasEnabled = GUI.enabled;
            var y = footer.y + FooterPadding / 2;
            for (var start = 0; start < footerWidths.Length; y += FooterRowHeight)
            {
                var end = EndOfFooterRow(start, innerWidth, out var usedWidth);
                var spacing = FooterGap + (innerWidth - usedWidth) / (end - start);
                var x = footer.x + FooterPadding;
                for (var i = start; i < end; ++i)
                {
                    var rect = new Rect(x, y, Mathf.Min(footerWidths[i], innerWidth), FooterRowHeight);
                    x += rect.width + spacing;
                    if (i == 0)
                    {
                        var enabled = GUI.Toggle(rect, options.Enabled, AutoStartLabel, autoStartStyle);
                        if (enabled != options.Enabled)
                        {
                            options.Enabled = enabled;
                            if (enabled) skipOnce = false;
                            WriteSettings();
                        }
                        continue;
                    }

                    GUI.enabled = wasEnabled && options.Enabled && saves.Length > 0;
                    var scene = i - 1;
                    var selected = scene == (int)options.Destination;
                    var label = selected ? selectedScenes[scene] : unselectedScenes[scene];
                    if (GUI.Toggle(rect, selected, label, radioLabel) && !selected)
                    {
                        options.Destination = (Destination)scene;
                        WriteSettings();
                    }
                }
                GUI.enabled = wasEnabled;
                start = end;
            }
        }

        private void DrawSaveList(Rect picker, float availableWidth)
        {
            var height = Mathf.Min(216, picker.y - 12, 34 + 25 * saves.Length);
            if (height < 45) return;
            var contentWidth = GUI.skin.label.CalcSize(new GUIContent("Saves")).x;
            var needsScroll = height < 34 + 25 * saves.Length;
            foreach (var save in saves)
                contentWidth = Mathf.Max(contentWidth, saveOption.CalcSize(new GUIContent(save)).x);
            var width = Mathf.Min(availableWidth, 440, Mathf.Ceil(contentWidth + 24 + (needsScroll ? 16 : 0)));
            GUILayout.BeginArea(new Rect(picker.x, picker.y - height - 6, width, height), GUI.skin.box);
            GUILayout.Label("Saves");
            savesScroll = GUILayout.BeginScrollView(savesScroll, false, needsScroll);
            foreach (var save in saves)
            {
                var selected = string.Equals(save, options.Save, StringComparison.OrdinalIgnoreCase);
                var chosen = GUILayout.Toggle(selected, new GUIContent(save, save), saveOption, GUILayout.MinWidth(0));
                if (chosen != selected)
                {
                    if (!selected) SelectSave(save);
                    savePicker = false;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void CycleSave(int direction)
        {
            var next = StartupOptions.CycleSave(saves, options.Save, direction);
            if (next != null) SelectSave(next);
        }

        private void SelectSave(string save)
        {
            options.Save = save;
            WriteSettings();
        }

        private StartupOptions ReadSettings()
        {
            var settings = new StartupOptions();
            try
            {
                if (!File.Exists(settingsPath)) return settings;
                var node = ConfigNode.Load(settingsPath)?.GetNode("DIRECT_QUICK_START");
                if (node == null) return settings;
                if (bool.TryParse(node.GetValue("enabled"), out var enabled)) settings.Enabled = enabled;
                var save = node.GetValue("save");
                if (StartupOptions.IsSaveName(save)) settings.Save = save;
                settings.Destination = StartupOptions.ParseDestination(node.GetValue("destination"));
            }
            catch (Exception ex)
            {
                Debug.LogWarning(Log + "Could not read settings: " + ex.Message);
                settings.Enabled = false;
            }
            return settings;
        }

        private string[] ReadSaveList()
        {
            try { return StartupOptions.DiscoverSaves(savesRoot); }
            catch (Exception ex)
            {
                Debug.LogWarning(Log + "Could not list saves: " + ex.Message);
                return new string[0];
            }
        }

        private void WriteSettings()
        {
            try
            {
                var root = new ConfigNode();
                var node = root.AddNode("DIRECT_QUICK_START");
                node.AddValue("enabled", options.Enabled);
                node.AddValue("save", options.Save);
                node.AddValue("destination", options.Destination);
                root.Save(settingsPath);
                message = null;
            }
            catch (Exception ex)
            {
                message = "Could not save settings. Changes apply to this launch.";
                Debug.LogWarning(Log + "Could not write settings: " + ex.Message);
            }
        }
    }
}
