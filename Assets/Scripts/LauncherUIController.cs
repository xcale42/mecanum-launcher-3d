using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Ultra-clean, minimal Engineering Demonstrator HUD (leaves >88% of viewport unobstructed!).
    ///   - Top-Left: compact 3-line status & telemetry pill (Mode, Cam/Shield, Spring bar, Ball/LDR, 4-wheel RPM)
    ///   - Top-Center: slim 5-camera preset strip (F1–F5)
    ///   - Top-Right: 3 slim utility pills (Slow-Mo, X-Ray, Settings)
    ///   - Bottom-Center: single streamlined action dock (Attack/Defense toggle + Fire/Loop/Refill/Oscillate)
    ///   - Esc Modal: Audio sliders + Tension/LDR/Chassis Lock/Reset/Fullscreen/Quit
    /// </summary>
    public class LauncherUIController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private LauncherGameManager gameManager;
        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private MecanumChassisController chassis;
        [SerializeField] private LauncherCameraController cameraController;
        [SerializeField] private LauncherAudio audioController;

        [Header("Root Panels")]
        [SerializeField] private CanvasGroup hudGroup;
        [SerializeField] private CanvasGroup pauseGroup;
        [SerializeField] private Image fadeOverlay;

        [Header("Top-Left Compact Telemetry Pill")]
        [SerializeField] private TextMeshProUGUI statusLine1Text;
        [SerializeField] private TextMeshProUGUI statusLine2Text;
        [SerializeField] private Image springBarFill;
        [SerializeField] private TextMeshProUGUI wheelRpmText;

        [Header("Top-Center Camera Strip (F1-F5)")]
        [SerializeField] private Button[] cameraPresetButtons;
        [SerializeField] private Image[] cameraPresetBgs;

        [Header("Top-Right Compact Utility Pills")]
        [SerializeField] private Button slowMoButton;
        [SerializeField] private TextMeshProUGUI slowMoLabel;
        [SerializeField] private Button cutawayButton;
        [SerializeField] private Image cutawayBg;
        [SerializeField] private Button pauseOpenButton;

        [Header("Bottom-Center Streamlined Action Dock")]
        [SerializeField] private Button modeAttackBtn;
        [SerializeField] private Image modeAttackBg;
        [SerializeField] private Button modeDefenseBtn;
        [SerializeField] private Image modeDefenseBg;
        [SerializeField] private Button fireSingleBtn;
        [SerializeField] private Button fireLoopBtn;
        [SerializeField] private Image fireLoopBg;
        [SerializeField] private Button refillBtn;
        [SerializeField] private Button defendToggleBtn;
        [SerializeField] private Image defendToggleBg;
        [SerializeField] private Button resetPoseBtn;

        [Header("Settings / Pause Modal (Esc)")]
        [SerializeField] private Button ldrAutoBtn;
        [SerializeField] private Image ldrAutoBg;
        [SerializeField] private Button lockChassisBtn;
        [SerializeField] private Image lockChassisBg;
        [SerializeField] private Slider powerSlider;
        [SerializeField] private TextMeshProUGUI powerLabel;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button resetAllButton;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Slider masterVolSlider;
        [SerializeField] private Slider sfxVolSlider;
        [SerializeField] private Slider ambientVolSlider;

        private float _displayedSpring;
        private Coroutine _fadeRoutine;

        public void BindReferences(
            LauncherGameManager gm,
            LauncherMechanism mech,
            MecanumChassisController chas,
            LauncherCameraController cam,
            LauncherAudio audioCtrl,
            CanvasGroup hudGrp,
            CanvasGroup pauseGrp,
            Image fadeImg,
            TextMeshProUGUI line1,
            TextMeshProUGUI line2,
            Image springFill,
            TextMeshProUGUI wheelRpm,
            Button[] camBtns, Image[] camBgs,
            Button slowBtn, TextMeshProUGUI slowLbl,
            Button cutBtn, Image cutBg,
            Button pauseBtn,
            Button mAtkBtn, Image mAtkBg, Button mDefBtn, Image mDefBg,
            Button fSingle, Button fLoop, Image fLoopBg,
            Button refBtn, Button defBtn, Image defBg, Button resetBtn,
            Button ldrBtn, Image ldrBg, Button lockBtn, Image lockBg,
            Slider pwrSl, TextMeshProUGUI pwrLbl,
            Button resBtn, Button resAllBtn, Button fsBtn, Button qBtn,
            Slider masterSl, Slider sfxSl, Slider ambSl)
        {
            gameManager = gm;
            mechanism = mech;
            chassis = chas;
            cameraController = cam;
            audioController = audioCtrl;

            hudGroup = hudGrp;
            pauseGroup = pauseGrp;
            fadeOverlay = fadeImg;

            statusLine1Text = line1;
            statusLine2Text = line2;
            springBarFill = springFill;
            wheelRpmText = wheelRpm;

            cameraPresetButtons = camBtns;
            cameraPresetBgs = camBgs;

            slowMoButton = slowBtn;
            slowMoLabel = slowLbl;
            cutawayButton = cutBtn;
            cutawayBg = cutBg;
            pauseOpenButton = pauseBtn;

            modeAttackBtn = mAtkBtn;
            modeAttackBg = mAtkBg;
            modeDefenseBtn = mDefBtn;
            modeDefenseBg = mDefBg;
            fireSingleBtn = fSingle;
            fireLoopBtn = fLoop;
            fireLoopBg = fLoopBg;
            refillBtn = refBtn;
            defendToggleBtn = defBtn;
            defendToggleBg = defBg;
            resetPoseBtn = resetBtn;

            ldrAutoBtn = ldrBtn;
            ldrAutoBg = ldrBg;
            lockChassisBtn = lockBtn;
            lockChassisBg = lockBg;
            powerSlider = pwrSl;
            powerLabel = pwrLbl;

            resumeButton = resBtn;
            resetAllButton = resAllBtn;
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
                gameManager.OnTelemetryChanged += RefreshButtonStates;
            }
        }

        private void OnDisable()
        {
            if (gameManager != null)
            {
                gameManager.OnStateChanged -= HandleStateChanged;
                gameManager.OnTelemetryChanged -= RefreshButtonStates;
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

            ApplyStateImmediate(gameManager != null ? gameManager.State : GameState.Running);
            RefreshButtonStates();
        }

        private void WireControls()
        {
            if (modeAttackBtn != null)
                modeAttackBtn.onClick.AddListener(() => { if (mechanism != null) mechanism.SetOperationMode(RobotOperationMode.Attack); });
            if (modeDefenseBtn != null)
                modeDefenseBtn.onClick.AddListener(() => { if (mechanism != null) mechanism.SetOperationMode(RobotOperationMode.Defense); });

            if (fireSingleBtn != null)
                fireSingleBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.TriggerSingleFireCycle();
                });

            if (fireLoopBtn != null)
                fireLoopBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetContinuousFire(!mechanism.ContinuousFireEnabled);
                });

            if (refillBtn != null)
                refillBtn.onClick.AddListener(() => { if (mechanism != null) mechanism.RefillMagazine(); });

            if (defendToggleBtn != null)
                defendToggleBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetDefenseOscillating(!mechanism.DefenseOscillating);
                });

            if (resetPoseBtn != null)
                resetPoseBtn.onClick.AddListener(() => { if (gameManager != null) gameManager.ResetRobotPose(); });

            if (slowMoButton != null)
                slowMoButton.onClick.AddListener(() => { if (gameManager != null) gameManager.CycleSimSpeed(); });

            if (cutawayButton != null)
                cutawayButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetCutaway(!mechanism.CutawayEnabled);
                });

            if (pauseOpenButton != null)
                pauseOpenButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (gameManager != null) gameManager.SetState(GameState.Paused);
                });

            if (ldrAutoBtn != null)
                ldrAutoBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetLdrAutoFire(!mechanism.LdrAutoFireEnabled);
                });

            if (lockChassisBtn != null)
                lockChassisBtn.onClick.AddListener(() => { if (gameManager != null) gameManager.ToggleChassisLock(); });

            if (powerSlider != null)
                powerSlider.onValueChanged.AddListener(v =>
                {
                    if (mechanism != null) mechanism.SetLaunchPower(v);
                    UpdatePowerLabel(v);
                });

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
                    if (gameManager != null) gameManager.SetState(GameState.Running);
                });
            if (resetAllButton != null)
                resetAllButton.onClick.AddListener(() => { if (gameManager != null) gameManager.ResetEntireDemo(); });
            if (fullscreenButton != null)
                fullscreenButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    Screen.fullScreen = !Screen.fullScreen;
                });
            if (quitButton != null)
                quitButton.onClick.AddListener(() => { if (gameManager != null) gameManager.QuitApplication(); });

            if (masterVolSlider != null)
                masterVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetMasterVolume(v); });
            if (sfxVolSlider != null)
                sfxVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetSfxVolume(v); });
            if (ambientVolSlider != null)
                ambientVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetAmbientVolume(v); });
        }

        private void Update()
        {
            float udt = Time.unscaledDeltaTime;

            if (mechanism != null)
            {
                bool isAtk = mechanism.Mode == RobotOperationMode.Attack;
                float targetSpring = Mathf.Clamp01(mechanism.SpringStretch01);
                _displayedSpring = Mathf.MoveTowards(_displayedSpring, targetSpring, udt * 10f);
                if (springBarFill != null)
                {
                    if (isAtk)
                    {
                        springBarFill.fillAmount = _displayedSpring;
                        springBarFill.color = Color.Lerp(LauncherPalette.AccentAmber, LauncherPalette.UiFireHover, _displayedSpring);
                    }
                    else
                    {
                        springBarFill.fillAmount = Mathf.InverseLerp(-2.0f, 2.0f, mechanism.ShieldLiftCm);
                        springBarFill.color = LauncherPalette.TargetTeal;
                    }
                }
                if (statusLine1Text != null)
                {
                    statusLine1Text.text = isAtk
                        ? $"攻擊 · 40T {mechanism.CamAngleDeg:000}° · 拉簧 {Mathf.RoundToInt(_displayedSpring * 100f)}%"
                        : $"防守 · 四連桿位移 {mechanism.ShieldLiftCm:+0.0;-0.0;0.0} cm";
                    statusLine1Text.color = isAtk ? LauncherPalette.AccentAmber : LauncherPalette.TargetTeal;
                }

                if (statusLine2Text != null)
                {
                    if (!isAtk)
                        statusLine2Text.text = "球桶：空倉搖動  |  LDR：無遮擋";
                    else
                        statusLine2Text.text = $"球桶：{mechanism.MagazineCount} 顆  |  {(mechanism.ChamberHasBall ? "發射位已入球" : "補球中")}  |  LDR {(mechanism.LdrBallDetected ? "有球" : "空")}";
                }
            }

            if (chassis != null && wheelRpmText != null)
            {
                wheelRpmText.text = $"麥克納姆 RPM  FL {chassis.RpmFL:+00;-00; 00}  FR {chassis.RpmFR:+00;-00; 00}  RL {chassis.RpmRL:+00;-00; 00}  RR {chassis.RpmRR:+00;-00; 00}";
            }
        }

        private void RefreshButtonStates()
        {
            if (mechanism != null)
            {
                bool isAtk = mechanism.Mode == RobotOperationMode.Attack;
                if (modeAttackBg != null)
                    modeAttackBg.color = isAtk ? LauncherPalette.UiFireNormal : LauncherPalette.UiButtonNormal;
                if (modeDefenseBg != null)
                    modeDefenseBg.color = !isAtk ? LauncherPalette.UiFeedNormal : LauncherPalette.UiButtonNormal;
                if (fireLoopBg != null)
                    fireLoopBg.color = mechanism.ContinuousFireEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
                if (defendToggleBg != null)
                    defendToggleBg.color = mechanism.DefenseOscillating ? LauncherPalette.UiFeedHover : LauncherPalette.UiButtonNormal;
                if (cutawayBg != null)
                    cutawayBg.color = mechanism.CutawayEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
                if (ldrAutoBg != null)
                    ldrAutoBg.color = mechanism.LdrAutoFireEnabled ? LauncherPalette.UiAutoNormal : LauncherPalette.UiButtonNormal;
            }

            if (gameManager != null && slowMoLabel != null)
                slowMoLabel.text = $"{gameManager.SimSpeed:0.##}x [T]";

            if (chassis != null && lockChassisBg != null)
                lockChassisBg.color = chassis.ChassisLocked ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;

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
            if (powerLabel != null)
                powerLabel.text = $"拉簧張力 {Mathf.RoundToInt(mult * 100f)}%";
        }

        private void HandleStateChanged(GameState state)
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(TransitionToState(state));
        }

        private IEnumerator TransitionToState(GameState state)
        {
            if (fadeOverlay != null)
            {
                fadeOverlay.raycastTarget = true;
                yield return EaseUtility.Tween(0.10f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = u * 0.48f;
                    fadeOverlay.color = c;
                }, EaseUtility.OutCubic, unscaled: true);
            }

            ApplyStateImmediate(state);
            RefreshButtonStates();

            if (fadeOverlay != null)
            {
                yield return EaseUtility.Tween(0.12f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = (1f - u) * 0.48f;
                    fadeOverlay.color = c;
                }, EaseUtility.OutCubic, unscaled: true);
                fadeOverlay.raycastTarget = false;
            }
        }

        private void ApplyStateImmediate(GameState state)
        {
            SetGroupVisible(hudGroup, state == GameState.Running);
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
    }
}
