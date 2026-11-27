using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using VRRange.UI;

namespace VRRange.Editor
{
    /// <summary>World-space VR menu, HUD, lane controls and results panels wired to <see cref="RangeUI"/>.</summary>
    public static partial class UiBuilder
    {
        const float PixelsPerMetre = 500f; // canvas scale 0.002: a 500 px wide panel is 1 m
        static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.075f, 0.86f);      // smoked glass
        static readonly Color ButtonColor = new Color(0.17f, 0.2f, 0.25f, 1f);          // slate
        static readonly Color ButtonPrimary = new Color(0.82f, 0.56f, 0.12f, 1f);       // amber call-to-action
        static readonly Color AccentColor = new Color(0.98f, 0.72f, 0.2f, 1f);
        static readonly Color TextMuted = new Color(0.72f, 0.75f, 0.8f, 1f);
        static TMP_FontAsset s_Font;
        static Sprite s_PanelSprite, s_ButtonSprite, s_OutlineSprite, s_ShadowSprite;
        static Sprite LoadSprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{RangePaths.ArtUI}/{name}.png");

        public static RangeUI Build(Transform sceneRoot)
        {
            SetupLog.Section("VR UI");
            s_Font = GetFont();
            s_PanelSprite = LoadSprite("ui_panel_rounded"); s_ButtonSprite = LoadSprite("ui_button"); s_OutlineSprite = LoadSprite("ui_outline"); s_ShadowSprite = LoadSprite("ui_shadow");
            EnsureEventSystem(sceneRoot);
            var root = new GameObject("RangeUI"); root.transform.SetParent(sceneRoot, false);
            var ui = root.AddComponent<RangeUI>();

            // Main menu: left of the spawn point, angled towards the player
            var menu = Panel(root, "MainMenuPanel", new Vector3(-1.35f, 1.38f, -0.75f), new Vector3(8f, -38f, 0f), 500, 690);
            Title(menu, "VR SHOOTING RANGE", 40);
            Label(menu, "SubTitle", "SELECT A MODE", 20, new Vector2(0, 262), 460, 34, TextMuted);
            ui.freePracticeButton = Button(menu, "FreePractice", "Free Practice", new Vector2(0, 192), 420, 74, ButtonPrimary);
            ui.accuracyButton = Button(menu, "Accuracy", "Accuracy Challenge", new Vector2(0, 104), 420, 74);
            ui.movingButton = Button(menu, "Moving", "Moving Target Challenge", new Vector2(0, 16), 420, 74);
            Divider(menu, new Vector2(0, -34), 440);
            ui.difficultyLabel = Label(menu, "DifficultyLabel", "Difficulty: Medium", 22, new Vector2(0, -66), 460, 34, AccentColor);
            ui.difficultyButtons = new[]
            {
                Button(menu, "Easy", "Easy", new Vector2(-145, -122), 128, 56), Button(menu, "Medium", "Medium", new Vector2(0, -122), 128, 56), Button(menu, "Hard", "Hard", new Vector2(145, -122), 128, 56)
            };
            ui.bestLabel = Label(menu, "BestLabel", "", 19, new Vector2(0, -176), 460, 30, TextMuted);
            Divider(menu, new Vector2(0, -204), 440);
            Label(menu, "Hint", "GRIP grab      TRIGGER fire      A / X reload      B / Y mode / bolt\nLEFT STICK teleport      RIGHT STICK turn", 16, new Vector2(0, -244), 460, 60, TextMuted);
            ui.endChallengeButton = Button(menu, "EndChallenge", "End Challenge", new Vector2(-105, -306), 200, 50);
            ui.exitButton = Button(menu, "Exit", "Exit", new Vector2(115, -306), 180, 50, new Color(0.42f, 0.14f, 0.14f));
            ui.mainMenuPanel = menu;

            // Lane controls: right of the spawn point
            var lane = Panel(root, "LaneControlsPanel", new Vector3(1.35f, 1.38f, -0.75f), new Vector3(8f, 38f, 0f), 500, 600);
            Title(lane, "TARGET CONTROLS", 34);
            Label(lane, "DistanceTitle", "DISTANCE", 20, new Vector2(0, 218), 460, 34, AccentColor);
            ui.distanceButtons = new[]
            {
                Button(lane, "D5", "5 m", new Vector2(-180, 160), 100, 60), Button(lane, "D10", "10 m", new Vector2(-60, 160), 100, 60),
                Button(lane, "D15", "15 m", new Vector2(60, 160), 100, 60), Button(lane, "D25", "25 m", new Vector2(180, 160), 100, 60)
            };
            Divider(lane, new Vector2(0, 122), 440);
            Label(lane, "MotionTitle", "TARGET MOTION", 20, new Vector2(0, 90), 460, 34, AccentColor);
            ui.motionButtons = new[]
            {
                Button(lane, "MStatic", "Static", new Vector2(-120, 30), 200, 56), Button(lane, "MHoriz", "Horizontal", new Vector2(120, 30), 200, 56),
                Button(lane, "MNearFar", "Near / Far", new Vector2(-120, -40), 200, 56), Button(lane, "MRandom", "Random", new Vector2(120, -40), 200, 56),
                Button(lane, "MPopUp", "Pop-up", new Vector2(-120, -110), 200, 56)
            };
            ui.resetTargetsButton = Button(lane, "ResetTargets", "Reset Targets", new Vector2(120, -110), 200, 56, ButtonPrimary);
            Divider(lane, new Vector2(0, -160), 440);
            ui.laneStatusLabel = Label(lane, "LaneStatus", "Distance 10 m   Motion: Static", 20, new Vector2(0, -192), 460, 40, Color.white);
            Divider(lane, new Vector2(0, -222), 440);
            ui.radioButton = Button(lane, "Radio", "Radio", new Vector2(0, -262), 440, 52);
            ui.laneControlsPanel = lane;

            // HUD above the centre lane shelf, facing the shooter
            var hud = Panel(root, "HudPanel", new Vector3(0f, 2.02f, 0.85f), new Vector3(14f, 0f, 0f), 720, 220); // canvases face -Z: visible to the shooter looking downrange
            ui.modeLabel = Label(hud, "Mode", "Free Practice", 30, new Vector2(0, 80), 720, 40, AccentColor);
            ui.scoreLabel = Label(hud, "Score", "Score 0", 34, new Vector2(-230, 25), 240, 44, Color.white);
            ui.shotsLabel = Label(hud, "Shots", "Shots 0   Hits 0", 26, new Vector2(60, 25), 300, 44, Color.white);
            ui.accuracyLabel = Label(hud, "Accuracy", "Accuracy 0%", 26, new Vector2(270, 25), 200, 44, Color.white);
            ui.timerLabel = Label(hud, "Timer", "Time 0.0s", 26, new Vector2(-230, -25), 240, 40, Color.white);
            ui.ammoLabel = Label(hud, "Ammo", "Pick a weapon from the counter or the rack", 22, new Vector2(110, -25), 440, 40, new Color(0.85f, 0.9f, 1f));
            ui.lastHitLabel = Label(hud, "LastHit", "", 30, new Vector2(-150, -75), 420, 44, AccentColor);
            ui.comboLabel = Label(hud, "Combo", "", 30, new Vector2(230, -75), 260, 44, new Color(1f, 0.55f, 0.2f));
            ui.hudPanel = hud;

            // Results: their own panel left of the main menu (outside the booths), so no menu is ever replaced
            var results = Panel(root, "ResultsPanel", ResultsPos, ResultsEuler, 500, 600);
            ui.resultsTitle = Title(results, "RESULTS", 38);
            ui.resultsBody = Label(results, "Body", "", 25, new Vector2(0, 50), 440, 320, Color.white, TextAlignmentOptions.TopLeft);
            ui.restartButton = Button(results, "Restart", "Restart", new Vector2(-110, -220), 200, 66, ButtonPrimary);
            ui.backToMenuButton = Button(results, "Menu", "Close", new Vector2(110, -220), 200, 66);
            ui.resultsPanel = results;
            results.SetActive(false);

            // Hint text on the HUD (first-launch help)
            ui.hintLabel = Label(hud, "Hint", "", 16, new Vector2(0, -105), 740, 24, new Color(0.7f, 0.7f, 0.7f));

            SetupLog.Ok("World-space UI built (menu, lane controls, HUD, results)");
            return ui;
        }

        static readonly Vector3 ResultsPos = new Vector3(-2.25f, 1.38f, -1.75f), ResultsEuler = new Vector3(8f, -85f, 0f); // ~100 deg left of the spawn view: never behind the main menu

        /// <summary>
        /// 0.4.1 scene patch (no rebuild): moves the results panel beside the main menu, renames its "Main Menu" button to
        /// "Close", and adds "End Challenge" to the main menu next to Exit. Idempotent.
        /// </summary>
        public static void PatchMenusInOpenScene()
        {
            s_Font = GetFont();
            s_PanelSprite = LoadSprite("ui_panel_rounded"); s_ButtonSprite = LoadSprite("ui_button"); s_OutlineSprite = LoadSprite("ui_outline"); s_ShadowSprite = LoadSprite("ui_shadow");
            var ui = Object.FindFirstObjectByType<RangeUI>(FindObjectsInactive.Include);
            if (ui == null) { SetupLog.Warn("RangeUI not found; menus not patched"); return; }
            if (ui.resultsPanel != null) { ui.resultsPanel.transform.localPosition = ResultsPos; ui.resultsPanel.transform.localRotation = Quaternion.Euler(ResultsEuler); }
            if (ui.backToMenuButton != null) { var t = ui.backToMenuButton.GetComponentInChildren<TMP_Text>(true); if (t != null) t.text = "Close"; }
            if (ui.mainMenuPanel != null)
            {
                var old = ui.mainMenuPanel.transform.Find("EndChallenge"); if (old != null) Object.DestroyImmediate(old.gameObject);
                ui.endChallengeButton = Button(ui.mainMenuPanel, "EndChallenge", "End Challenge", new Vector2(-105, -306), 200, 50);
                if (ui.exitButton != null) { var rt = ui.exitButton.GetComponent<RectTransform>(); rt.anchoredPosition = new Vector2(115, -306); }
            }
            if (ui.ammoLabel != null) ui.ammoLabel.text = "Pick a weapon from the counter or the rack";
            if (ui.mainMenuPanel != null) { var hint = ui.mainMenuPanel.transform.Find("Hint"); if (hint != null) hint.GetComponent<TMP_Text>().text = "GRIP grab      TRIGGER fire      A / X reload      B / Y mode / bolt\nLEFT STICK teleport      RIGHT STICK turn"; }
            if (ui.laneControlsPanel != null)
            {
                foreach (var n in new[] { "Radio", "RadioDivider" }) { var o = ui.laneControlsPanel.transform.Find(n); if (o != null) Object.DestroyImmediate(o.gameObject); }
                var d = Divider(ui.laneControlsPanel, new Vector2(0, -222), 440); if (d != null) d.name = "RadioDivider";
                ui.radioButton = Button(ui.laneControlsPanel, "Radio", "Radio", new Vector2(0, -262), 440, 52);
            }
            EditorUtility.SetDirty(ui);
            SetupLog.Ok("Menus patched: results beside the main menu, End Challenge button, menus never hide");
        }

        /// <summary>Digital scoreboard text on each booth's screen housing (built by EnvironmentBuilder).</summary>
        public static void BuildLaneScoreboards(Transform sceneRoot, System.Collections.Generic.List<VRRange.Targets.TargetLane> lanes)
        {
            if (s_Font == null) s_Font = GetFont();
            var root = new GameObject("LaneScoreboards"); root.transform.SetParent(sceneRoot, false);
            int n = 0;
            foreach (var lane in lanes)
            {
                if (lane == null) continue;
                float x = EnvironmentBuilder.LaneX(lane.LaneIndex);
                var go = new GameObject($"Scoreboard{lane.LaneIndex + 1}", typeof(RectTransform));
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(x, 2.62f, 0.95f - 0.052f); // on the screen face (-Z side of the housing)
                go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one / PixelsPerMetre;
                var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                go.GetComponent<RectTransform>().sizeDelta = new Vector2(420, 170);
                var text = Label(go, "Text", "LANE", 30, Vector2.zero, 410, 160, new Color(0.3f, 1f, 0.5f));
                text.alignment = TextAlignmentOptions.Center; text.fontStyle = FontStyles.Bold;
                var sb = go.AddComponent<VRRange.UI.LaneScoreboard>();
                sb.Initialize(lane, text);
                n++;
            }
            SetupLog.Ok($"{n} lane scoreboards built");
        }

        static void EnsureEventSystem(Transform sceneRoot)
        {
            var existing = Object.FindFirstObjectByType<EventSystem>();
            var go = existing != null ? existing.gameObject : new GameObject("EventSystem");
            go.transform.SetParent(sceneRoot, false);
            EditorRefs.Ensure<EventSystem>(go);
            var legacy = go.GetComponent<StandaloneInputModule>(); if (legacy != null) Object.DestroyImmediate(legacy);
            var module = EditorRefs.Ensure<XRUIInputModule>(go);
            module.enableXRInput = true; module.enableMouseInput = false; module.enableTouchInput = false;
        }

        static GameObject Panel(GameObject parent, string name, Vector3 pos, Vector3 euler, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = Vector3.one / PixelsPerMetre;
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = null;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(width, height);
            var bg = go.AddComponent<Image>(); bg.color = PanelColor; bg.sprite = s_PanelSprite; bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 0.5f;
            if (s_ShadowSprite != null)
            {
                var shadow = new GameObject("Shadow", typeof(RectTransform)); shadow.transform.SetParent(go.transform, false); shadow.transform.SetAsFirstSibling();
                var srt = shadow.GetComponent<RectTransform>(); srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = new Vector2(-24, -30); srt.offsetMax = new Vector2(24, 18);
                var simg = shadow.AddComponent<Image>(); simg.sprite = s_ShadowSprite; simg.type = Image.Type.Sliced; simg.color = new Color(0, 0, 0, 0.6f); simg.raycastTarget = false;
            }
            var border = new GameObject("Border", typeof(RectTransform)); border.transform.SetParent(go.transform, false);
            var brt = border.GetComponent<RectTransform>(); brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = new Vector2(4, 4); brt.offsetMax = new Vector2(-4, -4);
            var bimg = border.AddComponent<Image>(); bimg.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.55f); bimg.sprite = s_OutlineSprite; bimg.type = Image.Type.Sliced; bimg.pixelsPerUnitMultiplier = 0.5f; bimg.raycastTarget = false;
            return go;
        }

        static GameObject Divider(GameObject panel, Vector2 pos, float width)
        {
            var go = new GameObject("Divider", typeof(RectTransform)); go.transform.SetParent(panel.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(width, 2);
            var img = go.AddComponent<Image>(); img.color = new Color(1f, 1f, 1f, 0.12f); img.raycastTarget = false;
            return go;
        }

        static TMP_Text Title(GameObject panel, string text, float size)
        {
            var rt = panel.GetComponent<RectTransform>();
            var t = Label(panel, "Title", text, size, new Vector2(0, rt.sizeDelta.y * 0.5f - 50), rt.sizeDelta.x - 40, 70, AccentColor);
            var bar = new GameObject("TitleBar", typeof(RectTransform)); bar.transform.SetParent(panel.transform, false); bar.transform.SetAsFirstSibling(); bar.transform.SetSiblingIndex(1);
            var brt = bar.GetComponent<RectTransform>(); brt.anchoredPosition = new Vector2(0, rt.sizeDelta.y * 0.5f - 50); brt.sizeDelta = new Vector2(rt.sizeDelta.x - 12, 80);
            var img = bar.AddComponent<Image>(); img.color = new Color(0.1f, 0.11f, 0.14f, 1f); img.raycastTarget = false; img.sprite = s_PanelSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 0.5f;
            var line = new GameObject("TitleLine", typeof(RectTransform)); line.transform.SetParent(panel.transform, false); line.transform.SetSiblingIndex(2);
            var lrt = line.GetComponent<RectTransform>(); lrt.anchoredPosition = new Vector2(0, rt.sizeDelta.y * 0.5f - 92); lrt.sizeDelta = new Vector2(rt.sizeDelta.x - 40, 3);
            var limg = line.AddComponent<Image>(); limg.color = AccentColor; limg.raycastTarget = false;
            t.fontStyle = FontStyles.Bold; t.characterSpacing = 4f;
            return t;
        }

        static TMP_Text Label(GameObject panel, string name, string text, float size, Vector2 pos, float width, float height, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(panel.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(width, height);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.alignment = align; tmp.raycastTarget = false;
            if (s_Font != null) tmp.font = s_Font;
            return tmp;
        }

        static Button Button(GameObject panel, string name, string text, Vector2 pos, float width, float height, Color? color = null)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(panel.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(width, height);
            var img = go.AddComponent<Image>(); img.color = color ?? ButtonColor; img.sprite = s_ButtonSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 0.6f;
            var btn = go.AddComponent<Button>();
            var colors = btn.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.pressedColor = new Color(0.7f, 0.7f, 0.7f); colors.selectedColor = Color.white; colors.fadeDuration = 0.08f; btn.colors = colors;
            var outline = new GameObject("Outline", typeof(RectTransform)); outline.transform.SetParent(go.transform, false);
            var ort = outline.GetComponent<RectTransform>(); ort.anchorMin = Vector2.zero; ort.anchorMax = Vector2.one; ort.offsetMin = Vector2.zero; ort.offsetMax = Vector2.zero;
            var oimg = outline.AddComponent<Image>(); oimg.sprite = s_OutlineSprite; oimg.type = Image.Type.Sliced; oimg.pixelsPerUnitMultiplier = 0.6f; oimg.color = new Color(1f, 1f, 1f, 0.18f); oimg.raycastTarget = false;
            var lbl = Label(go, "Label", text, Mathf.Min(27f, height * 0.42f), Vector2.zero, width - 10, height, Color.white);
            lbl.fontStyle = FontStyles.Bold; lbl.characterSpacing = 1.5f;
            return btn;
        }

        /// <summary>Rajdhani (SIL Open Font License, Assets/Art/UI/Fonts) as an SDF font asset; falls back to the TMP default / a built-in font.</summary>
        public static TMP_FontAsset GetFont()
        {
            const string rajdhaniPath = RangePaths.Settings + "/Rajdhani SDF.asset";
            var rajdhani = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(rajdhaniPath);
            if (rajdhani == null)
            {
                var ttf = AssetDatabase.LoadAssetAtPath<Font>(RangePaths.ArtFonts + "/Rajdhani-SemiBold.ttf");
                if (ttf != null)
                {
                    rajdhani = TMP_FontAsset.CreateFontAsset(ttf, 80, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                    if (rajdhani != null)
                    {
                        RangePaths.EnsureFolder(RangePaths.Settings);
                        rajdhani.name = "Rajdhani SDF";
                        AssetDatabase.CreateAsset(rajdhani, rajdhaniPath);
                        if (rajdhani.material != null) { rajdhani.material.name = "Rajdhani SDF Material"; AssetDatabase.AddObjectToAsset(rajdhani.material, rajdhani); }
                        if (rajdhani.atlasTexture != null) { rajdhani.atlasTexture.name = "Rajdhani SDF Atlas"; AssetDatabase.AddObjectToAsset(rajdhani.atlasTexture, rajdhani); }
                        AssetDatabase.SaveAssets();
                        SetupLog.Ok("UI font: Rajdhani SemiBold (OFL) SDF asset created");
                    }
                }
            }
            if (rajdhani != null) return rajdhani;
            var settings = TMP_Settings.instance;
            if (settings != null && TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
            const string path = RangePaths.Settings + "/RangeUIFont SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) { SetupLog.Warn("No font available for UI text; import TMP Essentials (Window > TextMeshPro > Import TMP Essential Resources)."); return null; }
            var asset = TMP_FontAsset.CreateFontAsset(font);
            if (asset == null) return null;
            RangePaths.EnsureFolder(RangePaths.Settings);
            AssetDatabase.CreateAsset(asset, path);
            if (asset.material != null) { asset.material.name = "RangeUIFont Material"; AssetDatabase.AddObjectToAsset(asset.material, asset); }
            if (asset.atlasTexture != null) { asset.atlasTexture.name = "RangeUIFont Atlas"; AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset); }
            AssetDatabase.SaveAssets();
            SetupLog.Warn("TMP Essentials not imported; created a fallback dynamic font asset for the UI.");
            return asset;
        }
    }
}
