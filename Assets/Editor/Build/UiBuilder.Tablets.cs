using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using VRRange.Core;
using VRRange.UI;

namespace VRRange.Editor
{
    /// <summary>
    /// 0.5.0 booth tablets: one tablet per booth on an arm from the booth's right window frame, angled at the shooter. They
    /// replace the floating main-menu / target-control / results panels (removed); the downrange HUD stays.
    /// </summary>
    public static partial class UiBuilder
    {
        public const string TabletsRootName = "BoothTablets";
        const float TabletPixelsPerMetre = 2100f; // 800 px = 0.38 m screen
        const float TabletW = 800f, TabletH = 520f;
        static readonly Color TabletBg = new Color(0.035f, 0.04f, 0.05f, 0.97f);
        static readonly Color DangerColor = new Color(0.45f, 0.14f, 0.13f, 1f);

        /// <summary>Tablet pose for a lane: right of the shooter, just in front of the firing line, facing the shooter's eyes.</summary>
        public static Pose TabletPose(int lane)
        {
            float x = EnvironmentBuilder.LaneX(lane);
            var pos = new Vector3(x + 0.56f, 1.3f, 0.16f);
            var eye = new Vector3(x + 0.05f, 1.62f, -0.4f);
            return new Pose(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
        }

        /// <summary>Builds the five booth tablets and removes the old floating menu panels. Idempotent.</summary>
        public static int BuildTablets(Transform sceneRoot)
        {
            SetupLog.Section("Booth tablets");
            s_Font = GetFont();
            s_PanelSprite = LoadSprite("ui_panel_rounded"); s_ButtonSprite = LoadSprite("ui_button"); s_OutlineSprite = LoadSprite("ui_outline"); s_ShadowSprite = LoadSprite("ui_shadow");
            if (sceneRoot == null) { var r = GameObject.Find("--- Range ---"); sceneRoot = r != null ? r.transform : null; }
            var old = sceneRoot != null ? sceneRoot.Find(TabletsRootName) : GameObject.Find(TabletsRootName)?.transform;
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(TabletsRootName); root.transform.SetParent(sceneRoot, false);
            var body = MaterialLibrary.Existing("DarkMetal", () => MaterialLibrary.Flat("DarkMetal", new Color(0.12f, 0.12f, 0.13f), 0.45f, 0.7f));
            var arm = MaterialLibrary.Existing("MetalDark", () => MaterialLibrary.Pbr("pbr_metal_dark", "MetalDark", 2f));
            int n = 0;
            for (int lane = 0; lane < EnvironmentBuilder.LaneCount; lane++) { BuildTablet(root, lane, body, arm); n++; }

            // the floating panels are gone: the tablets are the menus now (the HUD downrange stays)
            var ui = Object.FindFirstObjectByType<RangeUI>(FindObjectsInactive.Include);
            if (ui != null)
            {
                foreach (var go in new[] { ui.mainMenuPanel, ui.laneControlsPanel, ui.resultsPanel }) if (go != null) Object.DestroyImmediate(go);
                ui.mainMenuPanel = null; ui.laneControlsPanel = null; ui.resultsPanel = null;
                ui.freePracticeButton = ui.accuracyButton = ui.movingButton = ui.exitButton = ui.endChallengeButton = ui.resetTargetsButton = ui.radioButton = ui.restartButton = ui.backToMenuButton = null;
                ui.difficultyButtons = null; ui.distanceButtons = null; ui.motionButtons = null;
                ui.difficultyLabel = null; ui.laneStatusLabel = null; ui.resultsTitle = null; ui.resultsBody = null; ui.bestLabel = null;
                if (ui.ammoLabel != null) ui.ammoLabel.text = "Pick a weapon off the armory wall (left wall)";
                EditorUtility.SetDirty(ui);
            }
            SetupLog.Ok($"{n} booth tablets built; floating menu panels removed");
            return n;
        }

        static void BuildTablet(GameObject parent, int lane, Material bodyMat, Material armMat)
        {
            var pose = TabletPose(lane);
            var tab = new GameObject($"Tablet{lane + 1}");
            tab.transform.SetParent(parent.transform, false);
            tab.transform.SetPositionAndRotation(pose.position, pose.rotation);
            int env = EditorRefs.Layer("Environment");
            // body: rugged case, bezel, and the arm to the window frame on the right
            const float bw = 0.41f, bh = 0.275f, bd = 0.02f;
            var caseGo = EditorRefs.MeshObject(tab, "Case", EditorMeshUtil.Box("TabletCase", new Vector3(bw, bh, bd), 4f), new[] { bodyMat }, Vector3.zero, default, env);
            foreach (var (nm, size, pos) in new[]
            {
                ("BumperTop", new Vector3(bw + 0.012f, 0.012f, bd + 0.006f), new Vector3(0f, bh * 0.5f, 0f)),
                ("BumperBottom", new Vector3(bw + 0.012f, 0.012f, bd + 0.006f), new Vector3(0f, -bh * 0.5f, 0f)),
                ("BumperLeft", new Vector3(0.012f, bh, bd + 0.006f), new Vector3(-bw * 0.5f, 0f, 0f)),
                ("BumperRight", new Vector3(0.012f, bh, bd + 0.006f), new Vector3(bw * 0.5f, 0f, 0f)),
            })
                EditorRefs.MeshObject(tab, nm, EditorMeshUtil.Box("Tablet" + nm, size, 8f), new[] { armMat }, pos, default, env);
            var back = tab.transform.TransformPoint(new Vector3(0f, 0f, bd * 0.5f + 0.01f));
            float divX = EnvironmentBuilder.LaneX(lane) + EnvironmentBuilder.LaneWidth * 0.5f - 0.03f;
            var mount = new Vector3(divX, back.y + 0.02f, back.z + 0.06f);
            var armGo = EditorRefs.MeshObject(parent, $"TabletArm{lane + 1}", EditorMeshUtil.Cylinder("TabletArm", 0.012f, 1f, 12, true), new[] { armMat }, Vector3.zero, default, env);
            armGo.transform.SetPositionAndRotation((back + mount) * 0.5f, Quaternion.LookRotation(mount - back));
            armGo.transform.localScale = new Vector3(1f, 1f, Vector3.Distance(back, mount));
            EditorRefs.MeshObject(parent, $"TabletMount{lane + 1}", EditorMeshUtil.Box("TabletMount", new Vector3(0.02f, 0.09f, 0.06f), 8f), new[] { armMat }, mount, default, env);
            EditorRefs.MeshObject(tab, "Hinge", EditorMeshUtil.Box("TabletHinge", new Vector3(0.06f, 0.06f, 0.02f), 8f), new[] { armMat }, new Vector3(0f, 0f, bd * 0.5f + 0.008f), default, env);
            EditorMeshUtil.Merge(tab, "TabletFrame", tab.GetComponentsInChildren<MeshFilter>().Where(m => m.name.StartsWith("Bumper") || m.name == "Hinge").ToList(), env); // one renderer

            // screen: a world-space canvas on the front face
            var screen = new GameObject("Screen", typeof(RectTransform));
            screen.transform.SetParent(tab.transform, false);
            screen.transform.localPosition = new Vector3(0f, 0f, -bd * 0.5f - 0.0015f);
            screen.transform.localScale = Vector3.one / TabletPixelsPerMetre;
            var canvas = screen.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            screen.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            screen.AddComponent<TrackedDeviceGraphicRaycaster>();
            screen.GetComponent<RectTransform>().sizeDelta = new Vector2(TabletW, TabletH);
            var bg = screen.AddComponent<Image>(); bg.color = TabletBg; bg.sprite = s_PanelSprite; bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 0.5f;

            var t = tab.AddComponent<RangeTablet>();
            t.laneIndex = lane; t.normalColor = ButtonColor; t.selectedColor = ButtonPrimary;
            // top bar
            RectImage(screen, "TopBar", new Vector2(0, 222), new Vector2(TabletW - 16, 64), new Color(0.09f, 0.1f, 0.13f, 1f));
            t.titleLabel = Label(screen, "Title", "VR SHOOTING RANGE", 30, new Vector2(0, 222), 460, 56, AccentColor);
            t.titleLabel.fontStyle = FontStyles.Bold; t.titleLabel.characterSpacing = 3f;
            t.homeButton = Button(screen, "Home", "< HOME", new Vector2(-318, 222), 140, 48);
            t.laneLabel = Label(screen, "Lane", $"LANE {lane + 1}", 22, new Vector2(330, 222), 120, 48, TextMuted);
            t.statusLabel = Label(screen, "Status", "", 20, new Vector2(0, 160), TabletW - 30, 58, Color.white);
            RectImage(screen, "StatusLine", new Vector2(0, 126), new Vector2(TabletW - 40, 2), new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.7f));
            t.toastLabel = Label(screen, "Toast", "", 21, new Vector2(0, -238), TabletW - 30, 38, AccentColor);
            t.toastLabel.fontStyle = FontStyles.Bold;

            t.pages = new GameObject[6];
            // HOME
            var home = Page(screen, "PageHome");
            t.pages[(int)TabletPage.Home] = home;
            t.homeTiles = new[]
            {
                Tile(home, "TilePractice", "FREE PRACTICE", "targets  distance  motion  speed", new Vector2(-255, 40), ButtonPrimary),
                Tile(home, "TileChallenges", "CHALLENGES", "accuracy  /  moving targets", new Vector2(0, 40)),
                Tile(home, "TileResults", "RESULTS", "your last challenge", new Vector2(255, 40)),
                Tile(home, "TileRadio", "RADIO", "jazz on the counter", new Vector2(-255, -120)),
                Tile(home, "TileHelp", "HOW TO PLAY", "controls  reloading  tips", new Vector2(0, -120)),
                Tile(home, "TileReset", "RESET TARGETS", "clear the hits", new Vector2(255, -120)),
            };
            // PRACTICE
            var pr = Page(screen, "PagePractice");
            t.pages[(int)TabletPage.Practice] = pr;
            t.targetTypeButtons = Row(pr, "TARGET", 88, new[] { "Bullseye", "Silhouette", "Steel", "Precision" });
            t.distanceButtons = Row(pr, "DISTANCE", 30, new[] { "5 m", "10 m", "15 m", "25 m" });
            t.motionButtons = Row(pr, "MOTION", -28, new[] { "Static", "Sideways", "Near / Far", "Random", "Pop-up" });
            t.speedButtons = Row(pr, "SPEED", -86, new[] { "Slow", "Normal", "Fast", "Extreme" });
            t.practiceNote = Label(pr, "Note", "", 18, new Vector2(0, -134), TabletW - 40, 40, TextMuted);
            t.resetTargetsButton = Button(pr, "ResetTargets", "Reset targets", new Vector2(-140, -184), 240, 46);
            t.practiceButton = Button(pr, "StartPractice", "Free Practice", new Vector2(140, -184), 240, 46, ButtonPrimary);
            // CHALLENGES
            var ch = Page(screen, "PageChallenges");
            t.pages[(int)TabletPage.Challenges] = ch;
            // 0.5.2 (owner: "what is the difference between hard, medium and easy?"): the page says exactly what each challenge is and
            // what the selected difficulty changes in it (RangeTablet fills the texts from the game settings)
            t.accuracyButton = Button(ch, "Accuracy", "ACCURACY", new Vector2(-190, 80), 360, 76, ButtonPrimary);
            SetButtonText(t.accuracyButton, "ACCURACY\n<size=62%>20 shots at a still target</size>", 25);
            t.movingButton = Button(ch, "Moving", "MOVING TARGETS", new Vector2(190, 80), 360, 76, ButtonPrimary);
            SetButtonText(t.movingButton, "MOVING TARGETS\n<size=62%>60 seconds, hit as many as you can</size>", 25);
            Label(ch, "DifficultyTitle", "DIFFICULTY", 19, new Vector2(-322, 12), 130, 40, AccentColor, TextAlignmentOptions.Left);
            t.difficultyButtons = new[]
            {
                Button(ch, "Easy", "Easy", new Vector2(-132, 12), 170, 52), Button(ch, "Medium", "Medium", new Vector2(48, 12), 170, 52), Button(ch, "Hard", "Hard", new Vector2(228, 12), 170, 52)
            };
            RectImage(ch, "DetailsBox", new Vector2(0, -78), new Vector2(TabletW - 30, 116), new Color(0.09f, 0.1f, 0.13f, 1f));
            t.challengeNote = Label(ch, "Details", "", 17, new Vector2(0, -78), TabletW - 56, 110, Color.white, TextAlignmentOptions.Left);
            t.bestLabel = Label(ch, "Best", "", 17, new Vector2(-150, -170), 440, 40, TextMuted, TextAlignmentOptions.Left);
            t.endChallengeButton = Button(ch, "EndChallenge", "End Challenge", new Vector2(250, -170), 240, 44, DangerColor);
            // RESULTS
            var rs = Page(screen, "PageResults");
            t.pages[(int)TabletPage.Results] = rs;
            t.resultsTitle = Label(rs, "ResultsTitle", "Results", 28, new Vector2(0, 88), TabletW - 40, 44, AccentColor);
            t.resultsTitle.fontStyle = FontStyles.Bold;
            t.resultsBody = Label(rs, "ResultsBody", "", 22, new Vector2(0, -24), TabletW - 70, 180, Color.white, TextAlignmentOptions.Top);
            t.restartButton = Button(rs, "Restart", "Play again", new Vector2(-140, -176), 240, 48, ButtonPrimary);
            t.resultsPracticeButton = Button(rs, "Practice", "Free Practice", new Vector2(140, -176), 240, 48);
            // RADIO
            var ra = Page(screen, "PageRadio");
            t.pages[(int)TabletPage.Radio] = ra;
            t.radioNowPlaying = Label(ra, "NowPlaying", "", 28, new Vector2(0, 66), TabletW - 60, 96, Color.white);
            t.radioNextButton = Button(ra, "Next", "Next station", new Vector2(-150, -34), 260, 58, ButtonPrimary);
            t.radioPowerButton = Button(ra, "Power", "Turn off", new Vector2(150, -34), 260, 58);
            t.volumeDownButton = Button(ra, "VolDown", "-", new Vector2(-170, -112), 90, 54);
            t.radioVolumeLabel = Label(ra, "Volume", "Volume 35%", 24, new Vector2(0, -112), 220, 50, Color.white);
            t.volumeUpButton = Button(ra, "VolUp", "+", new Vector2(170, -112), 90, 54);
            Label(ra, "Credit", "Music: Kevin MacLeod (incompetech.com), licensed CC BY 4.0", 15, new Vector2(0, -176), TabletW - 60, 30, TextMuted);
            // HELP
            var he = Page(screen, "PageHelp");
            t.pages[(int)TabletPage.Help] = he;
            Label(he, "HelpText",
                "<b><color=#FAB833>GRIP</color></b>  take a weapon off the armory wall (left wall)\n" +
                "<b><color=#FAB833>TRIGGER</color></b>  fire      <b><color=#FAB833>B / Y</color></b>  fire mode  |  sniper: work the bolt\n" +
                "<b><color=#FAB833>A / X</color></b>  drop the magazine\n" +
                "<b><color=#FAB833>RELOAD</color></b>  grab a magazine from the tray on your bench (or your hip pouch) and push it up into the gun - a ghost shows where it goes. Sniper: then work the bolt\n" +
                "<b><color=#FAB833>HEAVY RIFLES</color></b>  hold them with both hands - fired one-handed they get torn from your grip\n" +
                "<b><color=#FAB833>MOVE</color></b>  left stick teleport, right stick turn.  Touch this tablet with your finger, or point at it and pull the trigger.",
                21, new Vector2(0, -56), TabletW - 50, 310, Color.white, TextAlignmentOptions.TopLeft);
            foreach (var p in t.pages) if (p != null && p != home) p.SetActive(false);
            EditorUtility.SetDirty(t);
        }

        static GameObject Page(GameObject screen, string name)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(screen.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(TabletW, TabletH); rt.anchoredPosition = Vector2.zero;
            return go;
        }

        static GameObject RectImage(GameObject parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.AddComponent<Image>(); img.color = color; img.raycastTarget = false; img.sprite = s_PanelSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 0.5f;
            return go;
        }

        static Button Tile(GameObject page, string name, string title, string sub, Vector2 pos, Color? color = null)
        {
            var b = Button(page, name, title, pos, 240, 140, color);
            SetButtonText(b, $"{title}\n<size=58%><color=#C8CDD5>{sub}</color></size>", 27);
            return b;
        }

        static void SetButtonText(Button b, string text, float size)
        {
            var l = b.GetComponentInChildren<TMP_Text>(true); if (l == null) return;
            l.text = text; l.fontSize = size; l.enableWordWrapping = true; l.lineSpacing = -8f;
        }

        /// <summary>A labelled row of option buttons across the practice page.</summary>
        static Button[] Row(GameObject page, string label, float y, string[] options)
        {
            Label(page, label + "Label", label, 19, new Vector2(-318, y), 150, 40, AccentColor, TextAlignmentOptions.Left);
            float x0 = -222f, x1 = 380f, gap = 8f;
            float w = (x1 - x0 - gap * (options.Length - 1)) / options.Length;
            var res = new Button[options.Length];
            for (int i = 0; i < options.Length; i++)
                res[i] = Button(page, label + i, options[i], new Vector2(x0 + w * 0.5f + i * (w + gap), y), w, 48);
            return res;
        }
    }
}
