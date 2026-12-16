using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// File-driven editor commands for unattended sessions. Write a command name into
    /// Builds/Automation/request.txt; the result appears in Builds/Automation/result.txt.
    /// Enabled explicitly from the Sandbox menu for the current editor session, then polled once per second.
    /// Commands: state, course-report,
    /// rebuild-course, rebuild-boat, validate, capture, playtest, tour, save, stop-play, refresh,
    /// result-ui, review-result, result-report, race-camera-layout, review-hud-play, hud-report,
    /// probe x y z, bounds prefabPath, snapshot file.png [yaw pitch distance].
    /// </summary>
    [InitializeOnLoad]
    public static class SandboxAutomation
    {
        public const string Folder = "Builds/Automation";
        private const string RequestPath = Folder + "/request.txt", ResultPath = Folder + "/result.txt";
        private const string EnabledKey = "Noddsay.SandboxAutomation.Enabled";
        private const string EnableMenu = "noddsay/Sandbox/Enable File Automation (This Session)";
        private static double nextPoll;
        private static int errorCount;
        private static readonly StringBuilder RecentErrors = new StringBuilder();

        static SandboxAutomation()
        {
            SetEnabled(SessionState.GetBool(EnabledKey, false));
        }

        [MenuItem(EnableMenu)]
        private static void ToggleEnabled() => SetEnabled(!SessionState.GetBool(EnabledKey, false));

        [MenuItem(EnableMenu, true)]
        private static bool ValidateEnabledMenu()
        {
            Menu.SetChecked(EnableMenu, SessionState.GetBool(EnabledKey, false));
            return true;
        }

        private static void SetEnabled(bool enabled)
        {
            SessionState.SetBool(EnabledKey, enabled);
            EditorApplication.update -= Poll;
            Application.logMessageReceived -= OnLog;
            if (!enabled) return;
            EditorApplication.update += Poll;
            Application.logMessageReceived += OnLog;
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errorCount++;
            if (RecentErrors.Length < 6000) RecentErrors.AppendLine(type + ": " + condition);
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 1;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
            string command;
            try { command = File.ReadAllText(RequestPath).Trim(); File.Delete(RequestPath); }
            catch (IOException) { return; }
            string result;
            try { result = "OK " + command + "\n" + Execute(command); }
            catch (Exception e) { result = "FAIL " + command + "\n" + e; }
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ResultPath, result + "\n");
        }

        private static string Execute(string command)
        {
            switch (command)
            {
                case "state": return State();
                case "disable-automation": SetEnabled(false); return "session file automation disabled";
                case "prepare-rowers": RowerCatalogBuilder.Prepare(); return "rower catalog prepared; Artifacts/Vision179/characters.txt";
                case "setup-vision-race": VisionRaceSetup.SetupRiverSandbox(); return State();
                case "promote-scenes": return StagePromotion.All();
                case "hazard-report": return StagePromotion.HazardReport();
                case "flow-smoke": FrontendFlowSmoke.Run(); return "play mode started from Bootstrap; report in " + FrontendFlowSmoke.Report;
                case "flow-preparation": FrontendFlowSmoke.RunPreparation(); return "preparation review started; report in " + FrontendFlowSmoke.PreparationReport;
                case "flow-report": return File.Exists(FrontendFlowSmoke.Report) ? File.ReadAllText(FrontendFlowSmoke.Report) : "no report yet";
                case "verify-stage-playtest": StagePlaytestLauncher.Verify(); return "checking shared HUD and both boats";
                case "update-race-ranks": NodleihiSandboxBuilder.UpdateRaceRanks(); return "shared rank presentation updated";
                case "result-ui": ResultScreenPalette.Install(); return "result screen restyled with the Hyper Casual pack; " + ResultScreenPalette.PagePath;
                case "review-result": ResultSmileShutterReview.Run(); return "play mode started; report in " + ResultSmileShutterReview.Folder + "/review.txt";
                case "result-report": return File.Exists(ResultSmileShutterReview.Folder + "/review.txt") ? File.ReadAllText(ResultSmileShutterReview.Folder + "/review.txt") : "no report yet";
                case "race-camera-layout": RaceHudPackInstaller.ApplyCameraLayout(); return "race camera previews re-laid out from " + RaceHudPackInstaller.SettingsPath;
                case "review-hud-play": RaceHudLayoutReview.RunPlay(); return "play mode started; report in " + RaceHudLayoutReview.Report;
                case "hud-report": return File.Exists(RaceHudLayoutReview.Report) ? File.ReadAllText(RaceHudLayoutReview.Report) : "no report yet";
                case "verify-normal-entry": return StagePlaytestLauncher.VerifyNormalEntry();
                case "verify-standalone-play": return StagePlaytestLauncher.VerifyStandalone();
                case "stage-playtest-report": return File.Exists(StagePlaytestLauncher.Report) ? File.ReadAllText(StagePlaytestLauncher.Report) : "no report yet";
                case "item-playtest": ItemEffectsPlaytest.RunInEditor(); return "item effects play-mode verification started; report in " + ItemEffectsPlaytest.ReportPath;
                case "item-report": return File.Exists(ItemEffectsPlaytest.ReportPath) ? File.ReadAllText(ItemEffectsPlaytest.ReportPath) : "no report yet";
                case "item-checks": ItemGameplayChecks.Run(); return "item pickup, gate refill and inventory checks passed";
                case "rebuild-item-boxes":
                    OpenSceneForEditing(TropicalRiverSandboxBuilder.ScenePath);
                    ItemRaceSetup.RebuildRouteItemBoxes();
                    return ItemRaceSetup.DescribeOpenSceneBoxes() + "\n" + State();
                case "desert-item-rows": OpenSceneForEditing(DesertItemRows.ScenePath); return DesertItemRows.RebuildOpenScene() + "\n" + State();
                case "review-vision-race": VisionRaceReview.Run(); return "review started; Artifacts/Vision179/review.txt";
                case "vision-report": return VisionRaceReview.Describe();
                case "check-live-keyboard": VisionLiveKeyboardCheck.Run(); return "checking loaded-scene keyboard; Artifacts/Vision179/loaded-scene-keyboard.txt";
                case "rebuild-cave": TropicalRiverSandboxBuilder.RebuildCaveOnly(); return State();
                case "cave-review": CaveVisualReview.Run(); return "Cave Play-mode capture started; Builds/CaveReview/report.txt";
                case "course-report": return CourseReport();
                case "rebuild-course": TropicalRiverSandboxBuilder.RebuildCourseKeepingPresentation(); return CourseReport() + "\n" + State();
                case "validate": TropicalRiverSandboxBuilder.Validate(); return File.ReadAllText("Builds/Route90Preview/synty-validation.txt");
                case "capture": TropicalRiverSandboxBuilder.CaptureViews(); return "captured to Builds/Route90Preview";
                case "playtest": KeyboardBoatPlaytest.Run(); return "play mode started; results in Builds/BoatPrototype/playtest-results.txt";
                case "tour": CourseScreenshotTour.Run(); return "play mode started; results in " + CourseScreenshotTour.Report;
                case "save": EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets(); return "saved";
                case "stop-play": EditorApplication.isPlaying = false; return "stopping play mode";
                case "play": EditorApplication.EnterPlaymode(); return "starting normal Play";
                case "refresh": AssetDatabase.Refresh(); return "refreshed";
                case "rebuild-boat": KeyboardBoatSetup.Rebuild(); return AssetBounds(KeyboardBoatSetup.PrefabPath) + "\n" + State();
                case "rebuild-gates": TropicalRiverSandboxBuilder.RebuildCheckpointGates(); return GateReport() + "\n" + State();
                default:
                    if (command.StartsWith("place-crocodile ", StringComparison.Ordinal))
                        return StagePromotion.PlaceCrocodile(float.Parse(command.Substring(16).Trim(), System.Globalization.CultureInfo.InvariantCulture));
                    if (command.StartsWith("open-scene ", StringComparison.Ordinal))
                    {
                        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
                        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return "scene open cancelled";
                        EditorSceneManager.OpenScene(command.Substring("open-scene ".Length).Trim(), OpenSceneMode.Single);
                        return State();
                    }
                    if (command.StartsWith("stage-playtest ", StringComparison.Ordinal))
                    { StagePlaytestLauncher.RunScene(command.Substring("stage-playtest ".Length).Trim()); return "starting selected stage with shared HUD"; }
                    if (command.StartsWith("probe ", StringComparison.Ordinal)) return Probe(command.Substring(6));
                    if (command.StartsWith("bounds ", StringComparison.Ordinal)) return AssetBounds(command.Substring(7));
                    if (command.StartsWith("snapshot ", StringComparison.Ordinal)) return Snapshot(command.Substring(9));
                    if (command.StartsWith("plunge ", StringComparison.Ordinal))
                    {
                        // "plunge sink widthPad depthScale": re-place the plunge cascade in the open scene.
                        string[] parts = command.Substring(7).Trim().Split(' ');
                        return TropicalRiverSandboxBuilder.TuneCascade(ParseNumber(parts[0]), ParseNumber(parts[1]), ParseNumber(parts[2]));
                    }
                    throw new InvalidOperationException("Unknown command: " + command);
            }
        }

        /// <summary>Opens a scene for an unattended edit; refuses instead of prompting when the active scene has unsaved changes.</summary>
        private static void OpenSceneForEditing(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Scene active = SceneManager.GetActiveScene();
            if (active.path == path) return;
            if (active.isDirty) throw new InvalidOperationException("Save or revert " + active.path + " before opening " + path);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        /// <summary>Lists colliders under and around a world point: "probe x y z" (hull-sized overlap box plus a downward ray).</summary>
        private static string Probe(string arguments)
        {
            string[] parts = arguments.Split(' ');
            var point = new Vector3(ParseNumber(parts[0]), ParseNumber(parts[1]), ParseNumber(parts[2]));
            Physics.SyncTransforms();
            var builder = new StringBuilder();
            builder.AppendLine("Probe " + point.ToString("F2") + " surface=" + TropicalRiverCourse.Project(point).SurfaceHeight.ToString("F2"));
            foreach (RaycastHit hit in Physics.RaycastAll(point + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Collide))
                builder.AppendLine($"  ray hit y={hit.point.y:F2} {Path(hit.collider.transform)} trigger={hit.collider.isTrigger}");
            foreach (Collider collider in Physics.OverlapBox(point + Vector3.up * 0.2f, new Vector3(2.6f, 0.3f, 3.25f), Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                builder.AppendLine($"  hull overlap {Path(collider.transform)} trigger={collider.isTrigger} bounds={collider.bounds.min.ToString("F1")}..{collider.bounds.max.ToString("F1")}");
            return builder.ToString();
        }

        /// <summary>Renderer bounds of a prefab asset: "bounds Assets/.../Thing.prefab".</summary>
        private static string AssetBounds(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path.Trim());
            if (prefab == null) throw new InvalidOperationException("No prefab at " + path);
            var builder = new StringBuilder();
            bool any = false; var total = new Bounds();
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Bounds local = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : renderer.bounds;
                builder.AppendLine($"  {Path(renderer.transform)} localScale={renderer.transform.localScale} meshBounds center={local.center:F3} size={local.size:F3} world={renderer.bounds.center:F3} size={renderer.bounds.size:F3}");
                if (!any) { total = renderer.bounds; any = true; } else total.Encapsulate(renderer.bounds);
            }
            builder.AppendLine($"Total center={total.center:F3} size={total.size:F3} min={total.min:F3} max={total.max:F3}");
            var first = prefab.GetComponentInChildren<MeshFilter>();
            if (first != null && first.sharedMesh != null)
            {
                // Vertex count per 5 cm of height in the renderer's local space, to find deck tops and gunwales.
                var counts = new System.Collections.Generic.SortedDictionary<int, int>();
                foreach (Vector3 v in first.sharedMesh.vertices) { int bucket = Mathf.FloorToInt(v.y * 20f); counts[bucket] = counts.TryGetValue(bucket, out int n) ? n + 1 : 1; }
                builder.Append("Height histogram (" + first.name + "):");
                foreach (var pair in counts) builder.Append($" {pair.Key * 0.05f:F2}:{pair.Value}");
                builder.AppendLine();
            }
            return builder.ToString();
        }

        /// <summary>
        /// Renders the main camera to a PNG: "snapshot file.png" from the camera's current pose, or
        /// "snapshot file.png yaw pitch distance" orbiting the boat (yaw 0 = behind it, degrees),
        /// "snapshot file.png @ x y z yaw pitch" at a world pose, or "snapshot file.png course metres back up [yaw]".
        /// </summary>
        private static string Snapshot(string arguments)
        {
            string[] parts = arguments.Trim().Split(' ');
            Camera camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("No main camera.");
            Vector3 position = camera.transform.position; Quaternion rotation = camera.transform.rotation;
            try
            {
                if (parts.Length >= 7 && parts[1] == "@")
                {
                    // World pose: "snapshot file.png @ x y z yaw pitch".
                    var at = new Vector3(ParseNumber(parts[2]), ParseNumber(parts[3]), ParseNumber(parts[4]));
                    camera.transform.SetPositionAndRotation(at, Quaternion.Euler(ParseNumber(parts[6]), ParseNumber(parts[5]), 0f));
                }
                else if (parts.Length >= 5 && parts[1] == "course")
                {
                    // Course pose: "snapshot file.png course metres back up [yaw]" looks downstream from a point
                    // 'back' metres before the course distance, 'up' metres above its water, turned by yaw.
                    float metres = ParseNumber(parts[2]), back = ParseNumber(parts[3]), up = ParseNumber(parts[4]);
                    float yaw = parts.Length >= 6 ? ParseNumber(parts[5]) : 0f;
                    Vector3 focus = TropicalRiverCourse.CenterAtDistance(metres);
                    Vector3 eye = TropicalRiverCourse.CenterAtDistance(metres - back) + Vector3.up * up;
                    Quaternion look = Quaternion.LookRotation(focus - eye) * Quaternion.Euler(0f, yaw, 0f);
                    camera.transform.SetPositionAndRotation(eye, look);
                }
                else if (parts.Length >= 4)
                {
                    var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
                    if (boat == null) throw new InvalidOperationException("No boat to orbit.");
                    float yaw = ParseNumber(parts[1]), pitch = ParseNumber(parts[2]), distance = ParseNumber(parts[3]);
                    Vector3 focus = boat.transform.position + Vector3.up * 0.8f;
                    Quaternion look = boat.transform.rotation * Quaternion.Euler(pitch, 180f + yaw, 0f);
                    camera.transform.SetPositionAndRotation(focus - look * Vector3.forward * distance, look);
                }
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(parts[0])));
                // Share the capture path that already restores render targets and releases textures on failure.
                TropicalRiverSandboxBuilder.Capture(camera, parts[0]);
                return "saved " + parts[0];
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position, rotation);
            }
        }

        private static float ParseNumber(string value) => float.Parse(value, CultureInfo.InvariantCulture);

        private static string Path(Transform t)
        {
            string path = t.name;
            for (t = t.parent; t != null; t = t.parent) path = t.name + "/" + path;
            return path;
        }

        private static string GateReport()
        {
            var lines = new List<string>();
            foreach (var gate in Object.FindObjectsByType<CheckpointGate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var checkpoint = gate.Checkpoint;
                lines.Add($"checkpoint {gate.CheckpointIndex + 1} gate {checkpoint.Distance:F0} m respawn {checkpoint.RespawnDistance:F0} m at {gate.transform.GetChild(gate.transform.childCount - 1).position:F1}");
            }
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }

        private static string State()
        {
            Scene scene = SceneManager.GetActiveScene();
            var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
            var builder = new StringBuilder();
            builder.AppendLine("Scene=" + scene.path);
            builder.AppendLine("Playing=" + EditorApplication.isPlaying);
            builder.AppendLine("PlayModeStartScene=" + AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            builder.AppendLine("Dirty=" + scene.isDirty);
            builder.AppendLine("Compiling=" + EditorApplication.isCompiling);
            builder.AppendLine("Updating=" + EditorApplication.isUpdating);
            builder.AppendLine("ErrorsSinceLoad=" + errorCount);
            builder.AppendLine("Boat=" + (boat != null ? boat.transform.position.ToString("F2") : "none"));
            builder.AppendLine("LowLogs=" + Object.FindObjectsByType<LowLogObstacle>(FindObjectsSortMode.None).Length);
            builder.AppendLine("CaveAtmosphere=" + (Object.FindAnyObjectByType<CaveAtmosphere>() != null));
            builder.AppendLine("Lights=" + Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length);
            builder.AppendLine("AmbientSky=" + RenderSettings.ambientSkyColor + " AmbientIntensity=" + RenderSettings.ambientIntensity);
            builder.AppendLine("Sun=" + (RenderSettings.sun ? RenderSettings.sun.name + " intensity=" + RenderSettings.sun.intensity : "none"));
            builder.AppendLine("Renderers=" + Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length);
            if (RecentErrors.Length > 0) builder.AppendLine("RecentErrors:\n" + RecentErrors);
            return builder.ToString();
        }

        /// <summary>Length, turn balance, section metres and the height profile from the course table.</summary>
        public static string CourseReport()
        {
            float length = TropicalRiverCourse.ApproximateLength;
            TropicalRiverCourse.TurnTotals(out float left, out float right);
            var builder = new StringBuilder();
            builder.AppendLine($"Length={length:F2} m");
            builder.AppendLine($"TurnLeft={left:F1} deg TurnRight={right:F1} deg RatioLeftOverRight={left / Mathf.Max(right, 0.001f):F3} Net={right - left:+0.0;-0.0}");
            float maxSlope = 0, minSlope = 0;
            for (int i = 0; i <= 2000; i++)
            {
                float slope = TropicalRiverCourse.Slope(i / 2000f);
                maxSlope = Mathf.Max(maxSlope, slope); minSlope = Mathf.Min(minSlope, slope);
            }
            builder.AppendLine($"Heights: sky river {TropicalRiverCourse.SkyRiverHeight} m, cave {TropicalRiverCourse.CaveHeight} m, steepest climb {Mathf.Atan(maxSlope) * Mathf.Rad2Deg:F1} deg, steepest drop {Mathf.Atan(-minSlope) * Mathf.Rad2Deg:F1} deg");
            builder.AppendLine("Sections (t, metres, water height):");
            foreach (var section in TropicalRiverCourse.Sections)
                builder.AppendLine($"  {section.start:F3}  {section.start * length,6:F1} m  y={TropicalRiverCourse.SurfaceHeight(section.start),5:F1}  {section.name}");
            builder.AppendLine($"Rapids {TropicalRiverCourse.RapidsStart * length:F1}-{TropicalRiverCourse.RapidsEnd * length:F1} m, sky river {TropicalRiverCourse.OpenReachStart * length:F1}-{TropicalRiverCourse.OpenReachEnd * length:F1} m, plunge {TropicalRiverCourse.PlungeStart * length:F1}-{TropicalRiverCourse.PlungeEnd * length:F1} m, cave {TropicalRiverCourse.CaveStart * length:F1}-{TropicalRiverCourse.CaveEnd * length:F1} m");
            builder.Append("Low logs at:");
            foreach (float t in TropicalRiverCourse.LowLogParameters) builder.Append($" {t * length:F1} m");
            builder.AppendLine();
            foreach (var marker in TropicalRiverCourse.GameplayMarkers) builder.AppendLine($"Marker {marker.name}: {marker.t * length:F1} m");
            return builder.ToString();
        }
    }

    /// <summary>
    /// Play-mode run with test-only steering that captures Game view screenshots at course
    /// landmarks and logs section times. Output: Builds/Redesign/NN-name.png and tour-results.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class CourseScreenshotTour
    {
        private const string Flag = "Noddsay.CourseScreenshotTour";
        public const string Folder = "Builds/Redesign";
        public const string Report = Folder + "/tour-results.txt";
        // Travelled distance in metres at which each Game view shot is taken.
        private static readonly (float metres, string name)[] Shots =
        {
            (10f, "launch"), (37f, "log-1-approach"), (76f, "log-2"), (166f, "island-loop"), (262f, "rapids-climb"),
            (300f, "sky-river"), (318f, "plunge-lip"), (326f, "plunge-mid-air"), (334f, "plunge-falling"), (342f, "plunge-splash"), (350f, "cave-mouth"), (372f, "cave-bend"), (400f, "cave-deep"),
            (430f, "cave-exit"), (452f, "finish-straight")
        };
        private static KeyboardRowingBoat boat;
        private static int shot, strokeIndex;
        private static float nextStroke, started, originalTimeScale;
        private static bool originalBackground;
        private static string lastSection;

        static CourseScreenshotTour() { EditorApplication.playModeStateChanged += OnPlayModeChanged; }

        [MenuItem("noddsay/Sandbox/Screenshot Tour (Play Mode)")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            if (SceneManager.GetActiveScene().path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open Stage01_River first.");
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Report, "Course screenshot tour (test-only steering, 0.30 s cadence, ducks under logs)\n");
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false)) EditorApplication.delayCall += Begin;
            if (state == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(Flag, false))
            {
                File.AppendAllText(Report, "ABORTED: Play mode stopped before the tour finished.\n");
                Cleanup();
            }
        }

        private static void Begin()
        {
            if (!EditorApplication.isPlaying || !SessionState.GetBool(Flag, false)) return;
            boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
            if (boat == null) { File.AppendAllText(Report, "FAIL: No canoe in scene.\n"); Cleanup(); EditorApplication.isPlaying = false; return; }
            originalBackground = Application.runInBackground;
            originalTimeScale = Time.timeScale;
            Application.runInBackground = true;
            Time.timeScale = 1f;
            shot = strokeIndex = 0;
            started = nextStroke = Time.time;
            lastSection = null;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            try
            {
                if (!Application.isPlaying || boat == null) return;
                string section = TropicalRiverCourse.SectionName(boat.Progress);
                if (section != lastSection)
                {
                    Append($"{boat.ElapsedSeconds,6:F1}s  {boat.Progress,5:P0}  {section,-14}  speed={boat.Speed:F1}  y={boat.Body.position.y:F1}  hits={boat.LogHits}");
                    lastSection = section;
                }
                if (shot < Shots.Length && boat.RouteDistance >= Shots[shot].metres)
                {
                    string file = $"{Folder}/{shot:00}-{Shots[shot].name}.png";
                    ScreenCapture.CaptureScreenshot(file);
                    Append($"shot {file} at {boat.ElapsedSeconds:F1}s progress={boat.Progress:F3} pos={boat.Body.position.ToString("F1")} afloat={boat.IsAfloat} ducking={boat.IsDucking}");
                    shot++;
                }
                if (boat.HasFinished || Time.time - started > 240f)
                {
                    Append($"DONE finished={boat.HasFinished} elapsed={boat.ElapsedSeconds:F1}s strokes={boat.LeftStrokes}/{boat.RightStrokes} logHits={boat.LogHits} falls={boat.FallRecoveries} gates={boat.PassedCheckpoints}/{boat.CheckpointCount}");
                    Finish();
                    return;
                }
                bool nearLog = LowLogObstacle.NextAfter(boat.RouteDistance, 16f) != null;
                boat.SetDucking(KeyboardRowingBoat.OarSide.Left, nearLog);
                boat.SetDucking(KeyboardRowingBoat.OarSide.Right, nearLog);
                KeyboardBoatPlaytest.SteerAlongCourse(boat, 0.30f, ref nextStroke, ref strokeIndex);
            }
            catch (Exception e) { Append("EXCEPTION " + e); Finish(); }
        }

        private static void Append(string line) => File.AppendAllText(Report, line + "\n");

        private static void Finish()
        {
            Cleanup();
            EditorApplication.isPlaying = false;
        }

        private static void Cleanup()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Flag, false);
            Time.timeScale = originalTimeScale > 0 ? originalTimeScale : 1;
            Application.runInBackground = originalBackground;
        }
    }
}
