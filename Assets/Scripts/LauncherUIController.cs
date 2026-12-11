using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Tactile engineering HUD, Title screen, Pause/Settings menu, Dual-Motor interactive dock,
    /// camera preset bar, animated charge gauge, and floating score popups.
    /// Uses pre-baked embedded Traditional Chinese + English TMP SDF font for 100% portability.
    /// </summary>
    public class LauncherUIController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private LauncherGameManager gameManager;
        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private LauncherCameraController cameraController;
        [SerializeField] private LauncherAudio audioController;

        [Header("Root Panels")]
        [SerializeField] private CanvasGroup titleGroup;
        [SerializeField] private CanvasGroup hudGroup;
        [SerializeField] private CanvasGroup pauseGroup;
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private TextMeshProUGUI titlePromptText;
        [SerializeField] private Button titleStartButton;

        [Header("Telemetry HUD")]
        [SerializeField] private TextMeshProUGUI magCountText;
        [SerializeField] private TextMeshProUGUI chamberStatusText;
        [SerializeField] private TextMeshProUGUI scoreText;
        [SerializeField] private TextMeshProUGUI statsText;
        [SerializeField] private TextMeshProUGUI motorRpmText;
        [SerializeField] private Image chargeFillBar;
        [SerializeField] private TextMeshProUGUI chargePctText;
        [SerializeField] private TextMeshProUGUI speedBadgeText;
        [SerializeField] private RectTransform popupContainer;
        [SerializeField] private TMP_FontAsset uiFont;

        [Header("Action Buttons & Sliders")]
        [SerializeField] private Button fireButton;
        [SerializeField] private Button feedButton;
        [SerializeField] private Button autoButton;
        [SerializeField] private Button rapidButton;
        [SerializeField] private Image rapidButtonBg;
        [SerializeField] private Button refillButton;
        [SerializeField] private Button slowMoButton;
        [SerializeField] private Button cutawayButton;
        [SerializeField] private Image cutawayButtonBg;
        [SerializeField] private Button resetTargetsButton;
        [SerializeField] private Button pauseOpenButton;
        [SerializeField] private Slider powerSlider;
        [SerializeField] private TextMeshProUGUI powerValueText;
        [SerializeField] private Button manualLowerButton;
        [SerializeField] private Button manualUpperButton;

        [Header("Camera Presets")]
        [SerializeField] private Button[] cameraPresetButtons;
        [SerializeField] private Image[] cameraPresetBgs;

        [Header("Pause / Settings")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button resetAllButton;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Slider masterVolSlider;
        [SerializeField] private Slider sfxVolSlider;
        [SerializeField] private Slider ambientVolSlider;

        private float _displayedCharge;
        private float _displayedScore;
        private Coroutine _fadeRoutine;
        private bool _holdingLowerBtn;
        private bool _holdingUpperBtn;

        public void BindReferences(
            LauncherGameManager gm,
            LauncherMechanism mech,
            LauncherCameraController cam,
            LauncherAudio audioCtrl,
            TMP_FontAsset font,
            CanvasGroup titleGrp,
            CanvasGroup hudGrp,
            CanvasGroup pauseGrp,
            Image fadeImg,
            TextMeshProUGUI promptTxt,
            Button startBtn,
            TextMeshProUGUI magTxt,
            TextMeshProUGUI chamberTxt,
            TextMeshProUGUI scoreTxt,
            TextMeshProUGUI statsTxt,
            TextMeshProUGUI rpmTxt,
            Image chargeFill,
            TextMeshProUGUI chargePct,
            TextMeshProUGUI speedBadge,
            RectTransform popups,
            Button fireBtn,
            Button feedBtn,
            Button autoBtn,
            Button rapidBtn,
            Image rapidBg,
            Button refillBtn,
            Button slowBtn,
            Button cutBtn,
            Image cutBg,
            Button resetTgtBtn,
            Button pauseBtn,
            Slider pwrSlider,
            TextMeshProUGUI pwrTxt,
            Button manLowBtn,
            Button manUpBtn,
            Button[] camBtns,
            Image[] camBgs,
            Button resBtn,
            Button resetAllBtn,
            Button fsBtn,
            Button qBtn,
            Slider masterSl,
            Slider sfxSl,
            Slider ambSl)
        {
            gameManager = gm;
            mechanism = mech;
            cameraController = cam;
            audioController = audioCtrl;
            uiFont = font;

            titleGroup = titleGrp;
            hudGroup = hudGrp;
            pauseGroup = pauseGrp;
            fadeOverlay = fadeImg;
            titlePromptText = promptTxt;
            titleStartButton = startBtn;

            magCountText = magTxt;
            chamberStatusText = chamberTxt;
            scoreText = scoreTxt;
            statsText = statsTxt;
            motorRpmText = rpmTxt;
            chargeFillBar = chargeFill;
            chargePctText = chargePct;
            speedBadgeText = speedBadge;
            popupContainer = popups;

            fireButton = fireBtn;
            feedButton = feedBtn;
            autoButton = autoBtn;
            rapidButton = rapidBtn;
            rapidButtonBg = rapidBg;
            refillButton = refillBtn;
            slowMoButton = slowBtn;
            cutawayButton = cutBtn;
            cutawayButtonBg = cutBg;
            resetTargetsButton = resetTgtBtn;
            pauseOpenButton = pauseBtn;
            powerSlider = pwrSlider;
            powerValueText = pwrTxt;
            manualLowerButton = manLowBtn;
            manualUpperButton = manUpBtn;

            cameraPresetButtons = camBtns;
            cameraPresetBgs = camBgs;

            resumeButton = resBtn;
            resetAllButton = resetAllBtn;
            fullscreenButton = fsBtn;
            quitButton = qBtn;
            masterVolSlider = masterSl;
            sfxVolSlider = sfxSl;
            ambientVolSlider = ambSl;
        }

        private void Awake()
        {
            WireControls();
        }

        private void OnEnable()
        {
            if (gameManager != null)
            {
                gameManager.OnStateChanged += HandleStateChanged;
                gameManager.OnScorePopup += HandleScorePopup;
                gameManager.OnTelemetryChanged += RefreshStaticLabels;
            }
        }

        private void OnDisable()
        {
            if (gameManager != null)
            {
                gameManager.OnStateChanged -= HandleStateChanged;
                gameManager.OnScorePopup -= HandleScorePopup;
                gameManager.OnTelemetryChanged -= RefreshStaticLabels;
            }
        }

        private void Start()
        {
            if (audioController != null)
            {
                if (masterVolSlider != null) masterVolSlider.SetValueWithoutNotify(audioController.MasterVolume);
                if (sfxVolSlider != null) sfxVolSlider.SetValueWithoutNotify(audioController.SfxVolume);
                if (ambientVolSlider != null) ambientVolSlider.SetValueWithoutNotify(audioController.AmbientVolume);
            }
            if (powerSlider != null && mechanism != null)
            {
                powerSlider.SetValueWithoutNotify(mechanism.LaunchPowerMultiplier);
                UpdatePowerLabel(mechanism.LaunchPowerMultiplier);
            }

            if (gameManager != null)
                ApplyStateImmediate(gameManager.State);
            RefreshStaticLabels();
        }

        private void WireControls()
        {
            if (titleStartButton != null)
                titleStartButton.onClick.AddListener(() => { if (gameManager != null) gameManager.StartPlay(); });

            if (fireButton != null)
                fireButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.TriggerFireCycle();
                });

            if (feedButton != null)
                feedButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.TriggerFeedCycle();
                });

            if (autoButton != null)
                autoButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.TriggerAutoFeedAndFire();
                });

            if (rapidButton != null)
                rapidButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetRapidFire(!mechanism.RapidFireEnabled);
                    RefreshStaticLabels();
                });

            if (refillButton != null)
                refillButton.onClick.AddListener(() =>
                {
                    if (mechanism != null) mechanism.RefillMagazine();
                });

            if (slowMoButton != null)
                slowMoButton.onClick.AddListener(() =>
                {
                    if (gameManager != null) gameManager.CycleSimSpeed();
                });

            if (cutawayButton != null)
                cutawayButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetCutaway(!mechanism.CutawayEnabled);
                    RefreshStaticLabels();
                });

            if (resetTargetsButton != null)
                resetTargetsButton.onClick.AddListener(() =>
                {
                    if (gameManager != null) gameManager.ResetTargets();
                });

            if (pauseOpenButton != null)
                pauseOpenButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (gameManager != null) gameManager.SetState(GameState.Paused);
                });

            if (powerSlider != null)
                powerSlider.onValueChanged.AddListener(v =>
                {
                    if (mechanism != null) mechanism.SetLaunchPower(v);
                    UpdatePowerLabel(v);
                });

            WireHoldEvents(manualLowerButton, down => _holdingLowerBtn = down);
            WireHoldEvents(manualUpperButton, down => _holdingUpperBtn = down);

            if (cameraPresetButtons != null)
            {
                for (int i = 0; i < cameraPresetButtons.Length; i++)
                {
                    int idx = i;
                    if (cameraPresetButtons[i] != null)
                    {
                        cameraPresetButtons[i].onClick.AddListener(() =>
                        {
                            if (gameManager != null)
                                gameManager.SelectCameraPreset((LauncherCameraController.CameraPreset)idx);
                        });
                    }
                }
            }

            if (resumeButton != null)
                resumeButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (gameManager != null) gameManager.SetState(GameState.Playing);
                });

            if (resetAllButton != null)
                resetAllButton.onClick.AddListener(() =>
                {
                    if (gameManager != null) gameManager.ResetEntireSimulation();
                });

            if (fullscreenButton != null)
                fullscreenButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    Screen.fullScreen = !Screen.fullScreen;
                });

            if (quitButton != null)
                quitButton.onClick.AddListener(() =>
                {
                    if (gameManager != null) gameManager.QuitApplication();
                });

            if (masterVolSlider != null)
                masterVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetMasterVolume(v); });
            if (sfxVolSlider != null)
                sfxVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetSfxVolume(v); });
            if (ambientVolSlider != null)
                ambientVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetAmbientVolume(v); });
        }

        private static void WireHoldEvents(Button btn, System.Action<bool> onHold)
        {
            if (btn == null) return;
            var trigger = btn.gameObject.GetComponent<EventTrigger>();
            if (trigger == null) trigger = btn.gameObject.AddComponent<EventTrigger>();

            var downEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            downEntry.callback.AddListener(_ => onHold(true));
            trigger.triggers.Add(downEntry);

            var upEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            upEntry.callback.AddListener(_ => onHold(false));
            trigger.triggers.Add(upEntry);

            var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exitEntry.callback.AddListener(_ => onHold(false));
            trigger.triggers.Add(exitEntry);
        }

        private void Update()
        {
            float udt = Time.unscaledDeltaTime;

            // Title pulsing prompt (0.5 <-> 1.0 over ~1.6s on unscaled time)
            if (titlePromptText != null && gameManager != null && gameManager.State == GameState.Title)
            {
                float alpha = 0.50f + 0.50f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 1.25f));
                Color c = LauncherPalette.UiTextPrimary;
                c.a = alpha;
                titlePromptText.color = c;
            }

            if (mechanism != null && gameManager != null && gameManager.State == GameState.Playing)
            {
                if (_holdingLowerBtn) mechanism.SetManualLowerMotor(1f);
                if (_holdingUpperBtn) mechanism.SetManualUpperMotor(1f);

                // Smoothly tween charge bar (never snaps and never shows negative rebound%)
                float clampedCharge = Mathf.Clamp01(mechanism.Charge01);
                _displayedCharge = Mathf.MoveTowards(_displayedCharge, clampedCharge, udt * 4.5f);
                if (chargeFillBar != null)
                {
                    chargeFillBar.fillAmount = Mathf.Clamp01(_displayedCharge);
                    chargeFillBar.color = Color.Lerp(LauncherPalette.AccentAmber, LauncherPalette.UiFireHover, _displayedCharge);
                }
                if (chargePctText != null)
                    chargePctText.text = $"{Mathf.RoundToInt(Mathf.Clamp01(_displayedCharge) * 100f)}%";

                // Count-up animated score
                _displayedScore = Mathf.MoveTowards(_displayedScore, gameManager.Score, Mathf.Max(60f, Mathf.Abs(gameManager.Score - _displayedScore) * 5f) * udt);
                if (scoreText != null)
                    scoreText.text = Mathf.RoundToInt(_displayedScore).ToString();

                if (magCountText != null)
                    magCountText.text = $"{mechanism.MagazineCount} / {mechanism.MaxMagazineCapacity}";

                if (chamberStatusText != null)
                {
                    bool ready = mechanism.ChamberHasBall;
                    chamberStatusText.text = ready ? "發射槽：已上膛" : "發射槽：空倉";
                    chamberStatusText.color = ready ? LauncherPalette.UiReadyGreen : LauncherPalette.UiWarnAmber;
                }

                if (motorRpmText != null)
                {
                    motorRpmText.text = $"下馬達 {Mathf.RoundToInt(Mathf.Abs(mechanism.LowerMotorRpm)):000} RPM  |  上馬達 {Mathf.RoundToInt(Mathf.Abs(mechanism.UpperMotorRpm)):000} RPM";
                }
            }
        }

        private void RefreshStaticLabels()
        {
            if (gameManager != null)
            {
                if (statsText != null)
                {
                    statsText.text = $"射擊 {gameManager.ShotsFired} 發  ·  擊倒 {gameManager.TargetsHit} 靶  ·  最遠 {gameManager.BestDistanceCm:0.0} cm";
                }
                if (speedBadgeText != null)
                {
                    speedBadgeText.text = $"速度 {gameManager.SimSpeed:0.##}x";
                    speedBadgeText.color = gameManager.SimSpeed < 0.99f ? LauncherPalette.AccentAmber : LauncherPalette.UiTextPrimary;
                }
            }

            if (mechanism != null)
            {
                if (rapidButtonBg != null)
                    rapidButtonBg.color = mechanism.RapidFireEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
                if (cutawayButtonBg != null)
                    cutawayButtonBg.color = mechanism.CutawayEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
            }

            if (cameraController != null && cameraPresetBgs != null)
            {
                int active = (int)cameraController.ActivePreset;
                for (int i = 0; i < cameraPresetBgs.Length; i++)
                {
                    if (cameraPresetBgs[i] != null)
                        cameraPresetBgs[i].color = (i == active) ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
                }
            }
        }

        private void UpdatePowerLabel(float mult)
        {
            if (powerValueText != null)
                powerValueText.text = $"拉簧張力 {Mathf.RoundToInt(mult * 100f)}%";
        }

        private void HandleStateChanged(GameState state)
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(TransitionToState(state));
        }

        private IEnumerator TransitionToState(GameState state)
        {
            // 0.3s smooth palette fade transition (0.15s out + 0.15s in) on unscaled time
            if (fadeOverlay != null)
            {
                fadeOverlay.raycastTarget = true;
                yield return EaseUtility.Tween(0.14f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = u * 0.65f;
                    fadeOverlay.color = c;
                }, EaseUtility.OutCubic, unscaled: true);
            }

            ApplyStateImmediate(state);
            RefreshStaticLabels();

            if (fadeOverlay != null)
            {
                yield return EaseUtility.Tween(0.16f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = (1f - u) * 0.65f;
                    fadeOverlay.color = c;
                }, EaseUtility.OutCubic, unscaled: true);
                fadeOverlay.raycastTarget = false;
            }
        }

        private void ApplyStateImmediate(GameState state)
        {
            SetGroupVisible(titleGroup, state == GameState.Title);
            SetGroupVisible(hudGroup, state == GameState.Playing);
            SetGroupVisible(pauseGroup, state == GameState.Paused);
        }

        private static void SetGroupVisible(CanvasGroup cg, bool visible)
        {
            if (cg == null) return;
            cg.alpha = visible ? 1f : 0f;
            cg.interactable = visible;
            cg.blocksRaycasts = visible;
            cg.gameObject.SetActive(visible);
        }

        private void HandleScorePopup(int points, Vector3 worldPos)
        {
            if (popupContainer == null || Camera.main == null) return;
            StartCoroutine(AnimateFloatingPopup(points, worldPos));
        }

        private IEnumerator AnimateFloatingPopup(int points, Vector3 worldPos)
        {
            var go = new GameObject("ScorePopup", typeof(RectTransform));
            go.transform.SetParent(popupContainer, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (uiFont != null) tmp.font = uiFont;
            tmp.text = $"+{points}";
            tmp.fontSize = 32;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = LauncherPalette.AccentAmber;
            tmp.raycastTarget = false;

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(180f, 52f);

            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
            Vector2 startAnchored = new Vector2(
                (screenPos.x / Mathf.Max(1, Screen.width) - 0.5f) * 1920f,
                (screenPos.y / Mathf.Max(1, Screen.height) - 0.5f) * 1080f);

            yield return EaseUtility.Tween(0.75f, u =>
            {
                if (rt == null || tmp == null) return;
                rt.anchoredPosition = startAnchored + new Vector2(0f, u * 78f);
                float scale = u < 0.25f ? Mathf.Lerp(0.4f, 1.18f, EaseUtility.OutBack(u / 0.25f)) : Mathf.Lerp(1.18f, 0.92f, (u - 0.25f) / 0.75f);
                rt.localScale = Vector3.one * scale;
                Color c = LauncherPalette.AccentAmber;
                c.a = u < 0.65f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.65f) / 0.35f);
                tmp.color = c;
            }, null, unscaled: true);

            if (go != null) Destroy(go);
        }
    }
}
