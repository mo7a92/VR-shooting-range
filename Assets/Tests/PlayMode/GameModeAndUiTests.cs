using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using VRRange.Core;
using VRRange.Modes;
using VRRange.Scoring;
using VRRange.Targets;
using VRRange.UI;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>Game-mode state machine (countdown, timers, completion, restart, personal bests, combo) and the booth tablets / HUD driven through their buttons.</summary>
    public class GameModeAndUiTests
    {
        const string BestKeyPrefix = "VRRange.Best.";
        float m_TimeScale;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            m_TimeScale = Time.timeScale;
            foreach (GameMode m in System.Enum.GetValues(typeof(GameMode))) foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty))) PlayerPrefs.DeleteKey($"{BestKeyPrefix}{m}.{d}");
            yield return XrTestRig.LoadScene();
        }

        [UnityTearDown]
        public IEnumerator TearDown() { Time.timeScale = m_TimeScale; yield return null; }

        static RangeUI Ui() => Object.FindFirstObjectByType<RangeUI>();
        /// <summary>0.5.0: the booth tablets are the menus. The tablet in the centre booth (lane 3) is the default one used.</summary>
        static RangeTablet Tab(int lane = 2) => RangeTablet.All.First(t => t.laneIndex == lane);
        static void AllTablets(string when)
        {
            Assert.AreEqual(5, RangeTablet.All.Count, $"five tablets {when}");
            foreach (var t in RangeTablet.All) Assert.IsTrue(t.isActiveAndEnabled && t.gameObject.activeInHierarchy, $"tablet {t.laneIndex + 1} visible {when}");
            Assert.IsTrue(Ui().hudPanel.activeSelf, $"HUD visible {when}");
        }

        [UnityTest]
        public IEnumerator SceneStartsInFreePracticeWithTabletsOnTheirHomeScreens()
        {
            var gm = GameModeManager.Instance; var ui = Ui();
            Assert.AreEqual(GameMode.FreePractice, gm.CurrentMode); Assert.AreEqual(ModeState.Running, gm.State, "free practice runs immediately (untimed)");
            AllTablets("at start");
            foreach (var t in RangeTablet.All) { Assert.AreEqual(TabletPage.Home, t.Page); Assert.IsTrue(t.pages[0].activeSelf); Assert.IsFalse(t.pages[1].activeSelf); }
            Assert.AreEqual("Free Practice", ui.modeLabel.text);
            Assert.IsTrue(ScoreManager.Instance.IsTiming);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TabletTilesNavigateAndHomeReturns()
        {
            var t = Tab();
            string[] titles = { "FREE PRACTICE", "CHALLENGES", "RESULTS", "RADIO", "HOW TO PLAY" };
            for (int i = 0; i < 5; i++)
            {
                t.homeTiles[i].onClick.Invoke(); yield return null;
                Assert.AreEqual((TabletPage)(i + 1), t.Page);
                for (int p = 0; p < t.pages.Length; p++) Assert.AreEqual(p == i + 1, t.pages[p].activeSelf, $"only page {i + 1} shown");
                Assert.AreEqual(titles[i], t.titleLabel.text); Assert.IsTrue(t.homeButton.gameObject.activeSelf, "home button on sub pages");
                t.homeButton.onClick.Invoke(); yield return null;
                Assert.AreEqual(TabletPage.Home, t.Page); Assert.IsFalse(t.homeButton.gameObject.activeSelf);
            }
            Assert.AreEqual(TabletPage.Home, Tab(0).Page, "navigation is per tablet");
            var lane = GameModeManager.Instance.Lanes[0]; lane.Target.OnProjectileHit(new HitInfo { point = lane.Target.Face.position, normal = -lane.Target.Face.forward });
            Assert.AreEqual(1, lane.Target.HitsSinceReset);
            t.homeTiles[5].onClick.Invoke(); yield return null;
            Assert.AreEqual(0, lane.Target.HitsSinceReset, "the Reset Targets tile resets every lane");
        }

        [UnityTest]
        public IEnumerator AccuracyChallengeCountsDownThenRunsAndFinishesWithResults()
        {
            var gm = GameModeManager.Instance; var ui = Ui(); var t = Tab();
            var seconds = new List<int>(); gm.CountdownSecond += s => seconds.Add(s);
            var states = new List<ModeState>(); gm.StateChanged += s => states.Add(s);
            t.homeTiles[1].onClick.Invoke(); t.accuracyButton.onClick.Invoke();
            AllTablets("when a challenge starts");
            Assert.IsFalse(t.distanceButtons[0].interactable, "distance locked during a challenge"); Assert.IsFalse(t.resetTargetsButton.interactable);
            Assert.IsFalse(Tab(4).targetTypeButtons[1].interactable, "every tablet locks the practice controls");
            Assert.IsTrue(t.endChallengeButton.interactable, "End Challenge available while a challenge runs");
            Assert.IsFalse(t.accuracyButton.interactable, "no second start while one runs");
            Assert.AreEqual(ModeState.Countdown, gm.State); Assert.IsFalse(ScoreManager.Instance.IsTiming, "timer paused during countdown");
            yield return null;
            StringAssert.StartsWith("Ready", ui.timerLabel.text);
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 5f, "countdown to finish");
            CollectionAssert.AreEqual(new[] { 3, 2, 1, 0 }, seconds.Distinct().ToArray(), "countdown announces 3, 2, 1, GO");
            Assert.IsTrue(ScoreManager.Instance.IsTiming);
            StringAssert.Contains($"/{gm.Settings.accuracyChallengeShots}", ui.shotsLabel.text, "HUD shows the shot limit");
            Assert.IsTrue(gm.Lanes.All(l => l.Target.Type == TargetType.Bullseye), "challenges use the paper bullseye");
            ModeResult? result = null; gm.ModeFinished += r => result = r;
            for (int i = 0; i < gm.Settings.accuracyChallengeShots; i++) ScoreManager.Instance.RegisterShot();
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, ringName = "Bullseye", points = 10 });
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Finished, 4f, "finish after the shot limit");
            Assert.IsTrue(result.HasValue);
            Assert.AreEqual(gm.Settings.accuracyChallengeShots * 10, result.Value.maxPossibleScore);
            Assert.AreEqual(10, result.Value.stats.score); Assert.AreEqual(1, result.Value.stats.bullseyes);
            Assert.IsTrue(result.Value.isNewPersonalBest, "first result is a personal best");
            Assert.AreEqual(10, GameModeManager.PersonalBest(GameMode.AccuracyChallenge, gm.CurrentDifficulty));
            AllTablets("with the results");
            foreach (var tab in RangeTablet.All) Assert.AreEqual(TabletPage.Results, tab.Page, $"tablet {tab.laneIndex + 1} shows the results");
            Assert.IsFalse(t.endChallengeButton.interactable, "nothing to end once finished");
            StringAssert.Contains("Accuracy Challenge complete", t.resultsTitle.text);
            StringAssert.Contains($"10 / {gm.Settings.accuracyChallengeShots * 10}", t.resultsBody.text); StringAssert.Contains("NEW PERSONAL BEST", t.resultsBody.text);
            Assert.IsFalse(ScoreManager.Instance.IsTiming, "timer stops at the end");
            CollectionAssert.AreEqual(new[] { ModeState.Countdown, ModeState.Running, ModeState.Finishing, ModeState.Finished }, states, "state sequence: no second countdown/GO after the shot limit");
            Assert.AreEqual(4, seconds.Count, "countdown announcements happen exactly once per start (no replayed GO)");
        }

        [UnityTest]
        public IEnumerator MovingTargetChallengeEndsWhenTheTimerExpiresAndScoresWithMultiplier()
        {
            var gm = GameModeManager.Instance; var ui = Ui();
            Tab().difficultyButtons[2].onClick.Invoke();
            Assert.AreEqual(Difficulty.Hard, gm.CurrentDifficulty);
            Tab(0).movingButton.onClick.Invoke();
            Time.timeScale = 20f; // 60 s challenge in ~3 s of wall time; the manager uses scaled time
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 10f, "countdown");
            Assert.That(gm.TimeRemaining, Is.InRange(gm.Settings.movingChallengeSeconds - 8f, gm.Settings.movingChallengeSeconds), "timer starts near the configured duration (large scaled frames allowed)");
            Assert.IsTrue(gm.Lanes.All(l => l.Motion.Motion == gm.Settings.movingChallengeMotion), "lanes use the challenge motion");
            Assert.IsTrue(gm.Lanes.All(l => Mathf.Approximately(l.Motion.SpeedMultiplier, 1f)), "challenges run at the standard speed");
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 1, ringName = "Inner", points = 8 });
            float mult = gm.Settings.Profile(Difficulty.Hard).scoreMultiplier;
            Assert.AreEqual(Mathf.RoundToInt(8 * mult), ScoreManager.Instance.Stats.score, "hard multiplier applied");
            yield return null;
            StringAssert.StartsWith("Time ", ui.timerLabel.text);
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Finished, 20f, "timer to expire");
            Time.timeScale = 1f;
            Assert.AreEqual(0f, gm.TimeRemaining);
            Assert.AreEqual(GameMode.MovingTargetChallenge, gm.LastResult.mode); Assert.AreEqual(Difficulty.Hard, gm.LastResult.difficulty);
            Assert.AreEqual(TabletPage.Results, Tab().Page);
        }

        [UnityTest]
        public IEnumerator RestartResetsScoreAmmoTargetsAndCombo()
        {
            var gm = GameModeManager.Instance; var ui = Ui(); var t = Tab();
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            pistol.TryFire(); yield return null;
            Assert.Less(pistol.Rounds, pistol.MagazineSize);
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, points = 10 }); ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, points = 10 }); ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, points = 10 });
            Assert.AreEqual(3, gm.Combo); StringAssert.Contains("COMBO x3", ui.comboLabel.text);
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = -1, points = 0 });
            Assert.AreEqual(0, gm.Combo, "a miss resets the combo"); Assert.AreEqual(3, gm.BestCombo); Assert.AreEqual("", ui.comboLabel.text);
            var lane = gm.Lanes[0]; lane.Target.OnProjectileHit(new HitInfo { point = lane.Target.Face.position, normal = -lane.Target.Face.forward });
            Assert.AreEqual(1, lane.Target.HitsSinceReset);
            t.restartButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(0, ScoreManager.Instance.Stats.score); Assert.AreEqual(0, ScoreManager.Instance.Stats.shotsFired);
            Assert.AreEqual(pistol.MagazineSize, pistol.Rounds, "weapons refilled on restart");
            Assert.AreEqual(0, lane.Target.HitsSinceReset, "targets reset"); Assert.AreEqual(0, gm.Combo); Assert.AreEqual(0, gm.BestCombo);
            Assert.IsTrue(ui.hudPanel.activeSelf);
            t.resultsPracticeButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(GameMode.FreePractice, gm.CurrentMode); Assert.AreEqual(TabletPage.Practice, t.Page);
        }

        [UnityTest]
        public IEnumerator PersonalBestOnlyImprovesAndSurvivesRestart()
        {
            var gm = GameModeManager.Instance;
            gm.StartAccuracyChallenge();
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 5f, "countdown");
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, points = 10 }); ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 1, points = 8 });
            gm.Finish();
            Assert.AreEqual(18, gm.LastResult.personalBest); Assert.IsTrue(gm.LastResult.isNewPersonalBest);
            gm.Restart();
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 5f, "countdown 2");
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 3, points = 2 });
            gm.Finish();
            Assert.AreEqual(18, gm.LastResult.personalBest, "lower score keeps the old best"); Assert.IsFalse(gm.LastResult.isNewPersonalBest);
            Assert.AreEqual(18, PlayerPrefs.GetInt($"{BestKeyPrefix}{GameMode.AccuracyChallenge}.{gm.CurrentDifficulty}"));
            Assert.AreEqual(0, GameModeManager.PersonalBest(GameMode.MovingTargetChallenge, gm.CurrentDifficulty), "other modes untouched");
        }

        [UnityTest]
        public IEnumerator FinishIsIdempotentAndGradesFollowTheRatio()
        {
            var gm = GameModeManager.Instance;
            gm.StartAccuracyChallenge();
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 5f, "countdown");
            int finished = 0; gm.ModeFinished += _ => finished++;
            gm.Finish(); gm.Finish(); gm.Finish();
            Assert.AreEqual(1, finished, "Finish() twice must not emit two results");
            Assert.AreEqual("-", gm.LastResult.grade, "no shots: no grade");
            Assert.AreEqual("S", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, score = 95 }, 100));
            Assert.AreEqual("A", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, score = 80 }, 100));
            Assert.AreEqual("B", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, score = 60 }, 100));
            Assert.AreEqual("C", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, score = 40 }, 100));
            Assert.AreEqual("D", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, score = 10 }, 100));
            Assert.AreEqual("S", GameModeManager.GradeFor(new SessionStats { shotsFired = 10, hits = 10 }, 0), "untimed/unbounded modes grade by accuracy");
        }

        [UnityTest]
        public IEnumerator PracticeButtonsSetTargetsDistanceMotionSpeedAndDifficultyOnEveryLane()
        {
            var gm = GameModeManager.Instance; var t = Tab(); var other = Tab(4);
            t.difficultyButtons[2].onClick.Invoke();
            Assert.AreEqual(Difficulty.Hard, gm.CurrentDifficulty); StringAssert.Contains("Hard", t.bestLabel.text);
            t.difficultyButtons[0].onClick.Invoke(); Assert.AreEqual(Difficulty.Easy, gm.CurrentDifficulty);
            t.distanceButtons[3].onClick.Invoke(); Assert.AreEqual(25f, gm.CurrentDistance); StringAssert.Contains("25 m", t.practiceNote.text);
            t.motionButtons[4].onClick.Invoke(); Assert.AreEqual(TargetMotion.PopUp, gm.CurrentMotion); StringAssert.Contains("Pop-up", t.practiceNote.text);
            Assert.IsTrue(gm.Lanes.All(l => l.Motion.Motion == TargetMotion.PopUp && Mathf.Approximately(l.CurrentDistance, 25f)));
            // 0.5.0: target speed and target type
            t.speedButtons[3].onClick.Invoke();
            Assert.AreEqual(3, gm.CurrentSpeedIndex); StringAssert.Contains("Extreme", t.practiceNote.text);
            Assert.IsTrue(gm.Lanes.All(l => Mathf.Approximately(l.Motion.SpeedMultiplier, gm.Settings.speedPresets[3])), "every lane runs at the chosen speed");
            t.targetTypeButtons[2].onClick.Invoke();
            Assert.AreEqual(TargetType.Steel, gm.CurrentTargetType); StringAssert.Contains("Steel", t.practiceNote.text);
            Assert.IsTrue(gm.Lanes.All(l => l.Target.Type == TargetType.Steel), "every lane shows the steel plate");
            // the other tablets follow (highlights)
            Assert.AreEqual(other.selectedColor, (other.targetTypeButtons[2].targetGraphic as UnityEngine.UI.Image).color, "another booth's tablet highlights the same choice");
            Assert.AreEqual(other.normalColor, (other.targetTypeButtons[0].targetGraphic as UnityEngine.UI.Image).color);
            t.motionButtons[0].onClick.Invoke(); Assert.AreEqual(TargetMotion.Static, gm.CurrentMotion);
            t.resetTargetsButton.onClick.Invoke();
            yield return null;
            // changing difficulty mid-run re-applies the lane profile (and keeps the speed choice)
            t.motionButtons[1].onClick.Invoke(); t.difficultyButtons[2].onClick.Invoke(); yield return null;
            Assert.AreEqual(Difficulty.Hard, gm.CurrentDifficulty);
            Assert.AreEqual(gm.Settings.Profile(Difficulty.Hard).moveSpeed * gm.Settings.speedPresets[3], gm.Lanes[0].Motion.EffectiveSpeed, 1e-4f);
            t.targetTypeButtons[0].onClick.Invoke(); t.speedButtons[1].onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator HudLabelsReflectWeaponAndScoreEvents()
        {
            var gm = GameModeManager.Instance; var ui = Ui();
            var rifle = XrTestRig.Find(WeaponClass.Rifle);
            var hand = XrTestRig.MakeHand("R", new Vector3(0f, 1.4f, -1f), Quaternion.identity, UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, rifle);
            StringAssert.Contains("Rifle", ui.ammoLabel.text); StringAssert.Contains($"{rifle.MagazineSize}/{rifle.MagazineSize}", ui.ammoLabel.text); StringAssert.Contains("Semi", ui.ammoLabel.text);
            rifle.ToggleFireMode(); StringAssert.Contains("Auto", ui.ammoLabel.text);
            rifle.TryFire(); yield return null;
            StringAssert.Contains($"{rifle.MagazineSize - 1}/{rifle.MagazineSize}", ui.ammoLabel.text);
            StringAssert.Contains("Shots 1", ui.shotsLabel.text);
            rifle.StartReload(); yield return null;
            StringAssert.Contains("no magazine", ui.ammoLabel.text);
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = 0, ringName = "Bullseye", points = 10 });
            StringAssert.Contains("Bullseye  +10", ui.lastHitLabel.text); StringAssert.Contains("Score 10", ui.scoreLabel.text); StringAssert.Contains("Accuracy 100%", ui.accuracyLabel.text);
            ScoreManager.Instance.RegisterHit(new HitResult { ringIndex = -1, ringName = "Miss", points = 0 });
            Assert.AreEqual("Miss", ui.lastHitLabel.text);
            yield return XrTestRig.WaitSeconds(0.3f);
            StringAssert.Contains("no magazine", Tab().statusLabel.text, "the tablet status strip shows the held weapon's ammo");
        }

        [UnityTest]
        public IEnumerator UiIsWiredAndReadable()
        {
            var ui = Ui();
            foreach (var t in new[] { ui.modeLabel, ui.scoreLabel, ui.shotsLabel, ui.accuracyLabel, ui.timerLabel, ui.ammoLabel, ui.lastHitLabel, ui.comboLabel })
                Assert.IsNotNull(t, "HUD label reference missing");
            foreach (var canvas in ui.GetComponentsInChildren<Canvas>(true))
            {
                Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode);
                Assert.That(canvas.transform.lossyScale.x, Is.InRange(0.001f, 0.004f), $"{canvas.name} scale");
            }
            foreach (var text in ui.GetComponentsInChildren<TMP_Text>(true)) { Assert.GreaterOrEqual(text.fontSize, 16f, $"{text.name} font too small for VR"); Assert.IsNotNull(text.font); }
            Assert.Less(Vector3.Distance(ui.hudPanel.transform.position, new Vector3(0f, 1.5f, -1.4f)), 3.0f, "HUD within view of the spawn");
            foreach (var tab in RangeTablet.All)
            {
                var buttons = new List<UnityEngine.UI.Button> { tab.homeButton, tab.resetTargetsButton, tab.practiceButton, tab.accuracyButton, tab.movingButton, tab.endChallengeButton, tab.restartButton, tab.resultsPracticeButton, tab.radioNextButton, tab.radioPowerButton, tab.volumeDownButton, tab.volumeUpButton };
                buttons.AddRange(tab.homeTiles); buttons.AddRange(tab.targetTypeButtons); buttons.AddRange(tab.distanceButtons); buttons.AddRange(tab.motionButtons); buttons.AddRange(tab.speedButtons); buttons.AddRange(tab.difficultyButtons);
                foreach (var b in buttons) { Assert.IsNotNull(b, $"tablet {tab.laneIndex + 1}: button reference missing"); Assert.IsNotNull(b.GetComponentInChildren<TMP_Text>(true), $"{b.name} has no label"); }
                foreach (var l in new[] { tab.titleLabel, tab.laneLabel, tab.statusLabel, tab.toastLabel, tab.practiceNote, tab.bestLabel, tab.challengeNote, tab.resultsTitle, tab.resultsBody, tab.radioNowPlaying, tab.radioVolumeLabel })
                    Assert.IsNotNull(l, $"tablet {tab.laneIndex + 1}: label missing");
                var canvas = tab.GetComponentInChildren<Canvas>(true);
                Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode);
                Assert.IsNotNull(canvas.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>(), "the XR ray can press the tablet");
                // physical text size: at least a 7 mm glyph box (the tablet is read from ~60 cm)
                foreach (var text in tab.GetComponentsInChildren<TMP_Text>(true)) Assert.GreaterOrEqual(text.fontSize * canvas.transform.lossyScale.x, 0.007f, $"tablet text {text.name} too small");
                // in the booth, within arm's reach of the shooter, facing them
                var eye = new Vector3((tab.laneIndex - 2) * 1.6f, 1.6f, -0.4f);
                Assert.Less(Vector3.Distance(tab.transform.position, eye), 0.95f, $"tablet {tab.laneIndex + 1} within reach");
                Assert.Greater(Vector3.Dot(tab.transform.forward, (tab.transform.position - eye).normalized), 0.9f, $"tablet {tab.laneIndex + 1} faces the shooter");
            }
            Assert.IsNotNull(Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>());
            Assert.IsNotNull(Object.FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>(), "XRUIInputModule missing: VR rays could not click buttons");
            yield return null;
        }

        [UnityTest]
        public IEnumerator EndChallengeStopsAChallengeAndNoMenuEverDisappears()
        {
            // owner, headset round 4: no menu may disappear. 0.5.0: the menus are the booth tablets
            var gm = GameModeManager.Instance; var t = Tab(1);
            AllTablets("at start"); Assert.IsFalse(t.endChallengeButton.interactable, "nothing to end in free practice");
            t.movingButton.onClick.Invoke(); yield return null;
            AllTablets("in the countdown");
            yield return XrTestRig.WaitUntil(() => gm.State == ModeState.Running, 6f, "countdown");
            AllTablets("while the challenge runs"); Assert.IsTrue(t.endChallengeButton.interactable);
            StringAssert.Contains("sets the targets", Tab(3).practiceNote.text);
            t.endChallengeButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(ModeState.Finished, gm.State, "End Challenge finishes it"); Assert.AreEqual(TabletPage.Results, t.Page, "results shown");
            AllTablets("with the results open");
            t.homeButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(TabletPage.Home, t.Page); AllTablets("after leaving the results");
            t.homeTiles[0].onClick.Invoke(); t.practiceButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(GameMode.FreePractice, gm.CurrentMode);
            AllTablets("back in free practice"); Assert.IsTrue(t.distanceButtons[0].interactable, "target controls unlocked again");
        }

        [UnityTest]
        public IEnumerator LaneScoreboardUpdatesOnHitsAndResetsOnModeStart()
        {
            var gm = GameModeManager.Instance;
            var boards = Object.FindObjectsByType<LaneScoreboard>(FindObjectsSortMode.None);
            Assert.AreEqual(5, boards.Length);
            var lane = gm.Lanes[2];
            var board = boards.First(b => b.name.EndsWith("3"));
            var text = board.GetComponentInChildren<TMP_Text>();
            string before = text.text;
            lane.Target.OnProjectileHit(new HitInfo { point = lane.Target.Face.position, normal = -lane.Target.Face.forward });
            yield return null;
            Assert.AreNotEqual(before, text.text, "scoreboard reacts to a hit on its lane");
            StringAssert.Contains("10", text.text);
            gm.StartFreePractice(); yield return null;
            Assert.AreEqual(before, text.text, "mode start resets the lane board");
        }
    }
}
