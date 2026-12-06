using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VRRange.Audio;
using VRRange.Core;
using VRRange.Modes;
using VRRange.Scoring;
using VRRange.Targets;
using VRRange.Weapons;

namespace VRRange.UI
{
    public enum TabletPage { Home = 0, Practice = 1, Challenges = 2, Results = 3, Radio = 4, Help = 5 }

    /// <summary>
    /// 0.5.0 booth tablet (owner: "the menus should be like a tablet on the shooting windows and you navigate through it;
    /// tablets on all the windows"). One per booth, mounted on the booth's window frame. A home screen of tiles leads to
    /// pages: Free Practice (target type, distance, motion, speed), Challenges, Results, Radio and Help; a status strip
    /// (mode, score, shots, accuracy, time, ammo) stays on top of every page. All tablets drive the same
    /// <see cref="GameModeManager"/> and stay in step; nothing ever hides them. Every reference is assigned by UiBuilder.
    /// </summary>
    public class RangeTablet : MonoBehaviour
    {
        public static readonly List<RangeTablet> All = new List<RangeTablet>();

        public int laneIndex;
        [Header("Frame")]
        public GameObject[] pages = new GameObject[6];
        public Button homeButton;
        public TMP_Text titleLabel, laneLabel, statusLabel, toastLabel;
        [Header("Home tiles (Practice, Challenges, Results, Radio, Help, Reset targets)")]
        public Button[] homeTiles;
        [Header("Practice")]
        public Button[] targetTypeButtons, distanceButtons, motionButtons, speedButtons;
        public Button resetTargetsButton, practiceButton;
        public TMP_Text practiceNote;
        [Header("Challenges")]
        public Button accuracyButton, movingButton, endChallengeButton;
        public Button[] difficultyButtons;
        public TMP_Text bestLabel, challengeNote;
        [Header("Results")]
        public TMP_Text resultsTitle, resultsBody;
        public Button restartButton, resultsPracticeButton;
        [Header("Radio")]
        public TMP_Text radioNowPlaying, radioVolumeLabel;
        public Button radioNextButton, radioPowerButton, volumeDownButton, volumeUpButton;
        [Header("Colours")]
        public Color normalColor = new Color(0.17f, 0.2f, 0.25f, 1f);
        public Color selectedColor = new Color(0.82f, 0.56f, 0.12f, 1f);

        TabletPage m_Page = TabletPage.Home;
        float m_NextStatus, m_ToastUntil;
        readonly StringBuilder m_Sb = new StringBuilder(160);
        bool m_HasResults;

        public TabletPage Page => m_Page;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            var gm = GameModeManager.Instance;
            Bind(homeButton, () => ShowPage(TabletPage.Home));
            if (homeTiles != null)
                for (int i = 0; i < homeTiles.Length; i++)
                {
                    int idx = i;
                    Bind(homeTiles[i], () => { if (idx == 5) { gm?.ResetTargets(); Toast("Targets reset"); } else ShowPage((TabletPage)(idx + 1)); });
                }
            BindSet(targetTypeButtons, i => gm?.SetTargetTypeIndex(i));
            BindSet(distanceButtons, i => gm?.SetPracticeDistanceIndex(i));
            BindSet(motionButtons, i => gm?.SetPracticeMotionIndex(i));
            BindSet(speedButtons, i => gm?.SetPracticeSpeedIndex(i));
            Bind(resetTargetsButton, () => { gm?.ResetTargets(); Toast("Targets reset"); });
            Bind(practiceButton, () => { gm?.StartFreePractice(); });
            Bind(accuracyButton, () => gm?.StartAccuracyChallenge());
            Bind(movingButton, () => gm?.StartMovingTargetChallenge());
            Bind(endChallengeButton, () => { if (gm != null && gm.IsChallengeActive) gm.Finish(); });
            BindSet(difficultyButtons, i => gm?.SetDifficultyIndex(i));
            Bind(restartButton, () => gm?.Restart());
            Bind(resultsPracticeButton, () => { gm?.StartFreePractice(); ShowPage(TabletPage.Practice); });
            Bind(radioNextButton, () => JazzRadio.Instance?.Next());
            Bind(radioPowerButton, () => { var r = JazzRadio.Instance; if (r == null) return; if (r.IsOn) r.TurnOff(); else r.Play(0); });
            Bind(volumeDownButton, () => { var r = JazzRadio.Instance; if (r != null) r.Volume -= 0.1f; });
            Bind(volumeUpButton, () => { var r = JazzRadio.Instance; if (r != null) r.Volume += 0.1f; });

            if (gm != null)
            {
                gm.StateChanged += OnState; gm.ModeStarted += OnModeStarted; gm.ModeFinished += OnFinished; gm.SettingsChanged += Refresh;
                gm.CountdownSecond += OnCountdown;
            }
            if (JazzRadio.Instance != null) JazzRadio.Instance.Changed += OnRadio;
            Weapon.AnyWrenched += OnWrenched;
            if (laneLabel != null) laneLabel.text = $"LANE {laneIndex + 1}";
            SetText(resultsBody, "No challenge finished yet.\nStart one on the Challenges page.");
            ShowPage(TabletPage.Home);
            OnRadio(JazzRadio.Instance);
            UpdateStatus();
        }

        void OnDestroy()
        {
            var gm = GameModeManager.Instance;
            if (gm != null) { gm.StateChanged -= OnState; gm.ModeStarted -= OnModeStarted; gm.ModeFinished -= OnFinished; gm.SettingsChanged -= Refresh; gm.CountdownSecond -= OnCountdown; }
            if (JazzRadio.Instance != null) JazzRadio.Instance.Changed -= OnRadio;
            Weapon.AnyWrenched -= OnWrenched;
        }

        public void ShowPage(TabletPage page)
        {
            m_Page = page;
            if (pages != null) for (int i = 0; i < pages.Length; i++) if (pages[i] != null && pages[i].activeSelf != (i == (int)page)) pages[i].SetActive(i == (int)page);
            SetText(titleLabel, PageTitle(page));
            if (homeButton != null) homeButton.gameObject.SetActive(page != TabletPage.Home);
            Refresh();
        }

        static string PageTitle(TabletPage p) => p switch
        {
            TabletPage.Practice => "FREE PRACTICE",
            TabletPage.Challenges => "CHALLENGES",
            TabletPage.Results => "RESULTS",
            TabletPage.Radio => "RADIO",
            TabletPage.Help => "HOW TO PLAY",
            _ => "VR SHOOTING RANGE",
        };

        void OnState(ModeState s) => Refresh();
        void OnModeStarted(GameMode m) { if (m != GameMode.FreePractice) Toast($"{ModeName(m)}: get ready"); Refresh(); }
        void OnCountdown(int s) { if (s > 0) Toast(s.ToString(), 0.9f); else Toast("GO!", 0.8f); }
        void OnWrenched(Weapon w) => Toast($"The {w.DisplayName} was torn from your hand - hold heavy guns with both hands", 3.5f);

        void OnFinished(ModeResult r)
        {
            m_HasResults = true;
            SetText(resultsTitle, $"{ModeName(r.mode)} complete");
            m_Sb.Clear();
            m_Sb.Append("<size=130%><b>").Append(r.stats.score);
            if (r.maxPossibleScore > 0) m_Sb.Append(" / ").Append(r.maxPossibleScore);
            m_Sb.Append("</b></size>  points     Grade <b>").Append(r.grade).Append("</b>");
            m_Sb.Append("\nShots ").Append(r.stats.shotsFired).Append("    Hits ").Append(r.stats.hits).Append("    Accuracy ").Append(r.stats.AccuracyPercent.ToString("0")).Append('%');
            m_Sb.Append("\nBullseyes ").Append(r.stats.bullseyes).Append("    Best combo ").Append(r.bestCombo).Append("    Time ").Append(FormatTime(r.stats.elapsedSeconds));
            m_Sb.Append("\nDifficulty ").Append(r.difficulty);
            m_Sb.Append(r.isNewPersonalBest ? "\n<color=#F5C81A><b>NEW PERSONAL BEST!</b></color>" : $"\nPersonal best: {r.personalBest}");
            m_Sb.Append(r.maxPossibleScore > 0 ? "\n<size=72%><color=#B8BEC8>Grade: S from 90 % of the maximum score, A 75 %, B 55 %, C 35 %, else D</color></size>"
                                               : "\n<size=72%><color=#B8BEC8>Grade by hit rate: S from 90 %, A 75 %, B 55 %, C 35 %, else D</color></size>");
            SetText(resultsBody, m_Sb.ToString());
            ShowPage(TabletPage.Results);
        }

        void OnRadio(JazzRadio r)
        {
            if (r == null) { SetText(radioNowPlaying, "No radio in the range"); return; }
            SetText(radioNowPlaying, r.IsOn ? $"<b>{r.NowPlaying}</b>\n<size=70%>station {r.Station + 1} of {r.StationCount}</size>" : "<b>Radio off</b>");
            SetText(radioVolumeLabel, $"Volume {Mathf.RoundToInt(r.Volume * 100f)}%");
            var t = radioPowerButton != null ? radioPowerButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (t != null) t.text = r.IsOn ? "Turn off" : "Turn on";
        }

        /// <summary>Highlights the current choices and locks the practice controls while a challenge owns the targets.</summary>
        public void Refresh()
        {
            var gm = GameModeManager.Instance;
            if (gm == null) return;
            bool challenge = gm.IsChallengeActive;
            bool practice = gm.CurrentMode == GameMode.FreePractice;
            Highlight(targetTypeButtons, (int)gm.CurrentTargetType, !challenge);
            int di = -1; var presets = gm.Settings != null ? gm.Settings.distancePresets : null;
            if (presets != null) for (int i = 0; i < presets.Length; i++) if (Mathf.Approximately(presets[i], gm.CurrentDistance)) di = i;
            Highlight(distanceButtons, di, !challenge);
            Highlight(motionButtons, (int)gm.CurrentMotion, !challenge);
            Highlight(speedButtons, gm.CurrentSpeedIndex, !challenge);
            Highlight(difficultyButtons, (int)gm.CurrentDifficulty, true);
            if (resetTargetsButton != null) resetTargetsButton.interactable = !challenge;
            SetText(practiceNote, challenge ? $"{ModeName(gm.CurrentMode)} running: it sets the targets. End it on the Challenges page to change them."
                                            : practice ? $"{TargetScoring.DisplayName(gm.CurrentTargetType)}  |  {gm.CurrentDistance:0} m  |  {MotionName(gm.CurrentMotion)}  |  {gm.CurrentSpeedName}"
                                                       : "Challenge over. Tap Free Practice to set your own targets.");
            if (practiceButton != null) practiceButton.gameObject.SetActive(!practice || challenge);
            // one button left: centre it
            if (resetTargetsButton != null && practiceButton != null)
            {
                var rt = resetTargetsButton.GetComponent<RectTransform>();
                var y = rt.anchoredPosition.y;
                rt.anchoredPosition = new Vector2(practiceButton.gameObject.activeSelf ? -140f : 0f, y);
            }
            if (endChallengeButton != null) endChallengeButton.interactable = challenge;
            if (accuracyButton != null) accuracyButton.interactable = !challenge;
            if (movingButton != null) movingButton.interactable = !challenge;
            var d = gm.CurrentDifficulty;
            int bestAcc = GameModeManager.PersonalBest(GameMode.AccuracyChallenge, d), bestMov = GameModeManager.PersonalBest(GameMode.MovingTargetChallenge, d);
            SetText(bestLabel, $"Your best on {d}:  Accuracy {(bestAcc > 0 ? bestAcc.ToString() : "-")}   Moving {(bestMov > 0 ? bestMov.ToString() : "-")}");
            SetText(challengeNote, challenge ? $"<b>{ModeName(gm.CurrentMode)} in progress</b> on {d}.\n{DifficultyDetails(gm.Settings, d)}" : DifficultyDetails(gm.Settings, d));
            LabelDifficultyButtons(gm.Settings);
            if (!m_HasResults && resultsPracticeButton != null) resultsPracticeButton.interactable = true;
        }

        /// <summary>
        /// 0.5.2: what a difficulty means, in numbers from the game settings: the Accuracy Challenge's target distance and the
        /// Moving Target Challenge's speed, sideways travel, pop-up time and score multiplier.
        /// </summary>
        public static string DifficultyDetails(GameModeSettings s, Difficulty d)
        {
            if (s == null) return "";
            var p = s.Profile(d);
            int shots = s.accuracyChallengeShots;
            return $"<b><color=#FAB833>{d.ToString().ToUpperInvariant()}</color></b>\n" +
                   $"<b>Accuracy:</b> {shots} shots at a still bullseye {s.AccuracyDistance(d):0} m away. Score out of {shots * 10}, grade S to D.\n" +
                   $"<b>Moving targets:</b> {s.movingChallengeSeconds} s. Targets move at {p.moveSpeed:0.0} m/s up to {p.lateralRange:0.0} m to each side, " +
                   $"pop-ups stay up {p.popUpExposure:0.#} s. Every hit scores x{p.scoreMultiplier:0.#}.";
        }

        bool m_DifficultyLabelled;
        void LabelDifficultyButtons(GameModeSettings s)
        {
            if (m_DifficultyLabelled || s == null || difficultyButtons == null) return;
            m_DifficultyLabelled = true;
            for (int i = 0; i < difficultyButtons.Length && i < 3; i++)
            {
                var d = (Difficulty)i; var p = s.Profile(d);
                var t = difficultyButtons[i] != null ? difficultyButtons[i].GetComponentInChildren<TMP_Text>(true) : null;
                if (t == null) continue;
                t.text = $"{d}\n<size=60%>{s.AccuracyDistance(d):0} m  |  x{p.scoreMultiplier:0.#}</size>";
                t.enableWordWrapping = true; t.lineSpacing = -10f;
            }
        }

        void Update()
        {
            if (Time.unscaledTime >= m_NextStatus) { m_NextStatus = Time.unscaledTime + 0.2f; UpdateStatus(); }
            if (toastLabel != null && m_ToastUntil > 0f && Time.unscaledTime > m_ToastUntil) { m_ToastUntil = 0f; toastLabel.text = ""; }
        }

        void UpdateStatus()
        {
            var gm = GameModeManager.Instance; var sm = ScoreManager.Instance;
            m_Sb.Clear();
            m_Sb.Append("<color=#FAB833>").Append(gm != null ? ModeName(gm.CurrentMode) : "Range").Append("</color>");
            if (sm != null)
            {
                var s = sm.Stats;
                m_Sb.Append("   Score <b>").Append(s.score).Append("</b>   Shots ").Append(s.shotsFired);
                if (gm != null && gm.ShotLimit > 0) m_Sb.Append('/').Append(gm.ShotLimit);
                m_Sb.Append("   Hits ").Append(s.hits).Append("   ").Append(s.AccuracyPercent.ToString("0")).Append('%');
                if (gm != null && gm.State == ModeState.Countdown) m_Sb.Append("   Ready ").Append(Mathf.CeilToInt(gm.CountdownRemaining));
                else if (gm != null && gm.CurrentMode == GameMode.MovingTargetChallenge && gm.State == ModeState.Running) m_Sb.Append("   Time ").Append(gm.TimeRemaining.ToString("0.0")).Append('s');
                else m_Sb.Append("   ").Append(FormatTime(s.elapsedSeconds));
            }
            var held = Weapon.LastHeld;
            if (held != null && held.IsHeld) m_Sb.Append("\n<size=85%>").Append(held.DisplayName).Append("  ").Append(held.HasMagazine ? $"{held.Rounds}/{held.MagazineSize}" : "no magazine").Append("  ").Append(held.FireModeLabel).Append("</size>");
            else m_Sb.Append("\n<size=85%>Pick a weapon off the armory wall (left wall)</size>");
            SetText(statusLabel, m_Sb.ToString());
        }

        public void Toast(string message, float seconds = 2.2f)
        {
            if (toastLabel == null) return;
            toastLabel.text = message; m_ToastUntil = Time.unscaledTime + seconds;
        }

        void Highlight(Button[] set, int selected, bool interactable)
        {
            if (set == null) return;
            for (int i = 0; i < set.Length; i++)
            {
                if (set[i] == null) continue;
                set[i].interactable = interactable;
                var img = set[i].targetGraphic as Image; if (img != null) img.color = i == selected ? selectedColor : normalColor;
            }
        }

        void BindSet(Button[] set, System.Action<int> action)
        {
            if (set == null) return;
            for (int i = 0; i < set.Length; i++) { int idx = i; Bind(set[i], () => { action(idx); Refresh(); }); }
        }

        static void Bind(Button b, UnityEngine.Events.UnityAction action)
        {
            if (b == null) return;
            b.onClick.AddListener(() => { AudioManager.PlayUiClick(); action?.Invoke(); foreach (var t in All) t.Refresh(); });
        }

        static void SetText(TMP_Text t, string s) { if (t != null) t.text = s; }
        static string FormatTime(float seconds) { int m = (int)(seconds / 60f); float s = seconds - m * 60f; return m > 0 ? $"{m}:{s:00.0}" : $"{s:0.0}s"; }
        public static string MotionName(TargetMotion m) => m switch { TargetMotion.NearFar => "Near / Far", TargetMotion.PopUp => "Pop-up", _ => m.ToString() };
        public static string ModeName(GameMode m) => m switch
        {
            GameMode.FreePractice => "Free Practice",
            GameMode.AccuracyChallenge => "Accuracy Challenge",
            GameMode.MovingTargetChallenge => "Moving Target Challenge",
            _ => m.ToString()
        };
    }
}
