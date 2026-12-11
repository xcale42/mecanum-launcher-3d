using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Clean Engineering Mechanism Demonstrator UI (NO game/score clutter).
    /// Controls Attack (Lower compound-bow eccentric 40T cam) & Defense (Upper 4-bar parallelogram shield)
    /// separately, plus Team 14 Mecanum 4-wheel omnidirectional chassis drive & live RPM telemetry.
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

        [Header("Top-Left Mechanism Telemetry")]
        [SerializeField] private TextMeshProUGUI modeBadgeText;
        [SerializeField] private TextMeshProUGUI camTelemetryText;
        [SerializeField] private TextMeshProUGUI ldrStatusText;
        [SerializeField] private TextMeshProUGUI hopperStatusText;
        [SerializeField] private Image springBarFill;
        [SerializeField] private TextMeshProUGUI springPctText;
        [SerializeField] private TextMeshProUGUI wheelRpmText;

        [Header("Top-Right View & Sim Toolbar")]
        [SerializeField] private Button slowMoButton;
        [SerializeField] private TextMeshProUGUI slowMoLabel;
        [SerializeField] private Button cutawayButton;
        [SerializeField] private Image cutawayBg;
        [SerializeField] private Button lockChassisButton;
        [SerializeField] private Image lockChassisBg;
        [SerializeField] private Button resetPoseButton;
        [SerializeField] private Button pauseOpenButton;

        [Header("Bottom-Left Camera Presets & Mecanum Pad")]
        [SerializeField] private Button[] cameraPresetButtons;
        [SerializeField] private Image[] cameraPresetBgs;
        [SerializeField] private Button driveFwdBtn;
        [SerializeField] private Button driveBackBtn;
        [SerializeField] private Button driveLeftBtn;
        [SerializeField] private Button driveRightBtn;
        [SerializeField] private Button driveRotLBtn;
        [SerializeField] private Button driveRotRBtn;

        [Header("Bottom-Right Attack & Defense Mechanism Dock")]
        [SerializeField] private Button modeAttackBtn;
        [SerializeField] private Image modeAttackBg;
        [SerializeField] private Button modeDefenseBtn;
        [SerializeField] private Image modeDefenseBg;
        [SerializeField] private Button fireSingleBtn;
        [SerializeField] private Button fireLoopBtn;
        [SerializeField] private Image fireLoopBg;
        [SerializeField] private Button ldrAutoBtn;
        [SerializeField] private Image ldrAutoBg;
        [SerializeField] private Button refillBtn;
        [SerializeField] private Button defendToggleBtn;
        [SerializeField] private Image defendToggleBg;
        [SerializeField] private Button manualLowerBtn;
        [SerializeField] private Button manualUpperBtn;
        [SerializeField] private Slider powerSlider;
        [SerializeField] private TextMeshProUGUI powerLabel;

        [Header("Pause / Settings Modal")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button resetAllButton;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Slider masterVolSlider;
        [SerializeField] private Slider sfxVolSlider;
        [SerializeField] private Slider ambientVolSlider;

        private float _displayedSpring;
        private Coroutine _fadeRoutine;

        private bool _holdFwd, _holdBack, _holdLeft, _holdRight, _holdRotL, _holdRotR;
        private bool _holdManualLower, _holdManualUpper;
        private bool _hadUiDrive;
        private bool _hadUiManual;

        public void BindReferences(
            LauncherGameManager gm,
            LauncherMechanism mech,
            MecanumChassisController chas,
            LauncherCameraController cam,
            LauncherAudio audioCtrl,
            CanvasGroup hudGrp,
            CanvasGroup pauseGrp,
            Image fadeImg,
            TextMeshProUGUI modeBadge,
            TextMeshProUGUI camTelem,
            TextMeshProUGUI ldrTxt,
            TextMeshProUGUI hopperTxt,
            Image springFill,
            TextMeshProUGUI springPct,
            TextMeshProUGUI wheelRpm,
            Button slowBtn, TextMeshProUGUI slowLbl,
            Button cutBtn, Image cutBg,
            Button lockBtn, Image lockBg,
            Button resetBtn, Button pauseBtn,
            Button[] camBtns, Image[] camBgs,
            Button dFwd, Button dBack, Button dLeft, Button dRight, Button dRotL, Button dRotR,
            Button mAtkBtn, Image mAtkBg, Button mDefBtn, Image mDefBg,
            Button fSingle, Button fLoop, Image fLoopBg,
            Button ldrBtn, Image ldrBg, Button refBtn,
            Button defBtn, Image defBg,
            Button mLow, Button mUp,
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

            modeBadgeText = modeBadge;
            camTelemetryText = camTelem;
            ldrStatusText = ldrTxt;
            hopperStatusText = hopperTxt;
            springBarFill = springFill;
            springPctText = springPct;
            wheelRpmText = wheelRpm;

            slowMoButton = slowBtn;
            slowMoLabel = slowLbl;
            cutawayButton = cutBtn;
            cutawayBg = cutBg;
            lockChassisButton = lockBtn;
            lockChassisBg = lockBg;
            resetPoseButton = resetBtn;
            pauseOpenButton = pauseBtn;

            cameraPresetButtons = camBtns;
            cameraPresetBgs = camBgs;
            driveFwdBtn = dFwd;
            driveBackBtn = dBack;
            driveLeftBtn = dLeft;
            driveRightBtn = dRight;
            driveRotLBtn = dRotL;
            driveRotRBtn = dRotR;

            modeAttackBtn = mAtkBtn;
            modeAttackBg = mAtkBg;
            modeDefenseBtn = mDefBtn;
            modeDefenseBg = mDefBg;
            fireSingleBtn = fSingle;
            fireLoopBtn = fLoop;
            fireLoopBg = fLoopBg;
            ldrAutoBtn = ldrBtn;
            ldrAutoBg = ldrBg;
            refillBtn = refBtn;
            defendToggleBtn = defBtn;
            defendToggleBg = defBg;
            manualLowerBtn = mLow;
            manualUpperBtn = mUp;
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

            if (ldrAutoBtn != null)
                ldrAutoBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetLdrAutoFire(!mechanism.LdrAutoFireEnabled);
                });

            if (refillBtn != null)
                refillBtn.onClick.AddListener(() => { if (mechanism != null) mechanism.RefillMagazine(); });

            if (defendToggleBtn != null)
                defendToggleBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetDefenseOscillating(!mechanism.DefenseOscillating);
                });

            if (slowMoButton != null)
                slowMoButton.onClick.AddListener(() => { if (gameManager != null) gameManager.CycleSimSpeed(); });

            if (cutawayButton != null)
                cutawayButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetCutaway(!mechanism.CutawayEnabled);
                });

            if (lockChassisButton != null)
                lockChassisButton.onClick.AddListener(() => { if (gameManager != null) gameManager.ToggleChassisLock(); });

            if (resetPoseButton != null)
                resetPoseButton.onClick.AddListener(() => { if (gameManager != null) gameManager.ResetRobotPose(); });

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

            WireHold(driveFwdBtn, d => _holdFwd = d);
            WireHold(driveBackBtn, d => _holdBack = d);
            WireHold(driveLeftBtn, d => _holdLeft = d);
            WireHold(driveRightBtn, d => _holdRight = d);
            WireHold(driveRotLBtn, d => _holdRotL = d);
            WireHold(driveRotRBtn, d => _holdRotR = d);
            WireHold(manualLowerBtn, d => _holdManualLower = d);
            WireHold(manualUpperBtn, d => _holdManualUpper = d);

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

        private static void WireHold(Button btn, System.Action<bool> cb)
        {
            if (btn == null) return;
            var trig = btn.gameObject.GetComponent<EventTrigger>();
            if (trig == null) trig = btn.gameObject.AddComponent<EventTrigger>();

            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(_ => cb(true));
            trig.triggers.Add(down);

            var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            up.callback.AddListener(_ => cb(false));
            trig.triggers.Add(up);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => cb(false));
            trig.triggers.Add(exit);
        }

        private void Update()
        {
            float udt = Time.unscaledDeltaTime;

            if (gameManager != null)
            {
                float x = (_holdRight ? 1f : 0f) - (_holdLeft ? 1f : 0f);
                float y = (_holdFwd ? 1f : 0f) - (_holdBack ? 1f : 0f);
                float r = (_holdRotR ? 1f : 0f) - (_holdRotL ? 1f : 0f);
                bool anyDrive = Mathf.Abs(x) > 0f || Mathf.Abs(y) > 0f || Mathf.Abs(r) > 0f;
                if (anyDrive || _hadUiDrive)
                {
                    gameManager.SetUiDrive(x, y, r);
                    _hadUiDrive = anyDrive;
                }

                float ml = _holdManualLower ? 1f : 0f;
                float mu = _holdManualUpper ? 1f : 0f;
                bool anyMan = ml > 0f || mu > 0f;
                if (anyMan || _hadUiManual)
                {
                    gameManager.SetUiManualMotors(ml, mu);
                    _hadUiManual = anyMan;
                }
            }

            if (mechanism != null)
            {
                float targetSpring = Mathf.Clamp01(mechanism.SpringStretch01);
                _displayedSpring = Mathf.MoveTowards(_displayedSpring, targetSpring, udt * 6f);
                if (springBarFill != null)
                {
                    springBarFill.fillAmount = _displayedSpring;
                    springBarFill.color = Color.Lerp(LauncherPalette.AccentAmber, LauncherPalette.UiFireHover, _displayedSpring);
                }
                if (springPctText != null)
                    springPctText.text = $"{Mathf.RoundToInt(_displayedSpring * 100f)}%";

                if (camTelemetryText != null)
                    camTelemetryText.text = $"40T 偏心輪 {mechanism.CamAngleDeg:000}°  |  擋板位移 {mechanism.ShieldLiftCm:+0.0;-0.0;0.0} cm";

                if (hopperStatusText != null)
                {
                    if (mechanism.Mode == RobotOperationMode.Defense)
                        hopperStatusText.text = "球桶：空倉（防守搖動中）";
                    else
                        hopperStatusText.text = $"球桶：{mechanism.MagazineCount} / {mechanism.MaxMagazineCapacity} 顆  |  {(mechanism.ChamberHasBall ? "發射位已入球" : "等待補球")}";
                }

                if (ldrStatusText != null)
                {
                    bool hit = mechanism.LdrBallDetected;
                    ldrStatusText.text = hit ? "LDR (GPIO34)：遮光偵測到球" : "LDR (GPIO34)：無遮擋";
                    ldrStatusText.color = hit ? LauncherPalette.UiReadyGreen : LauncherPalette.UiTextSecondary;
                }
            }

            if (chassis != null && wheelRpmText != null)
            {
                wheelRpmText.text = $"麥克納姆輪 RPM  FL {chassis.RpmFL:+00;-00; 00}  FR {chassis.RpmFR:+00;-00; 00}  RL {chassis.RpmRL:+00;-00; 00}  RR {chassis.RpmRR:+00;-00; 00}";
            }
        }

        private void RefreshButtonStates()
        {
            if (mechanism != null)
            {
                bool isAtk = mechanism.Mode == RobotOperationMode.Attack;
                if (modeBadgeText != null)
                {
                    modeBadgeText.text = isAtk ? "目前模式：攻擊（偏心輪蓄力彈射）" : "目前模式：防守（空倉平行四邊形上下搖動）";
                    modeBadgeText.color = isAtk ? LauncherPalette.AccentAmber : LauncherPalette.TargetTeal;
                }
                if (modeAttackBg != null)
                    modeAttackBg.color = isAtk ? LauncherPalette.UiFireNormal : LauncherPalette.UiButtonNormal;
                if (modeDefenseBg != null)
                    modeDefenseBg.color = !isAtk ? LauncherPalette.UiFeedNormal : LauncherPalette.UiButtonNormal;
                if (fireLoopBg != null)
                    fireLoopBg.color = mechanism.ContinuousFireEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
                if (ldrAutoBg != null)
                    ldrAutoBg.color = mechanism.LdrAutoFireEnabled ? LauncherPalette.UiAutoNormal : LauncherPalette.UiButtonNormal;
                if (defendToggleBg != null)
                    defendToggleBg.color = mechanism.DefenseOscillating ? LauncherPalette.UiFeedHover : LauncherPalette.UiButtonNormal;
                if (cutawayBg != null)
                    cutawayBg.color = mechanism.CutawayEnabled ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
            }

            if (gameManager != null && slowMoLabel != null)
            {
                slowMoLabel.text = $"慢動作 {gameManager.SimSpeed:0.##}x [T]";
            }

            if (chassis != null && lockChassisBg != null)
            {
                lockChassisBg.color = chassis.ChassisLocked ? LauncherPalette.UiButtonActive : LauncherPalette.UiButtonNormal;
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
                yield return EaseUtility.Tween(0.12f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = u * 0.55f;
                    fadeOverlay.color = c;
                }, EaseUtility.OutCubic, unscaled: true);
            }

            ApplyStateImmediate(state);
            RefreshButtonStates();

            if (fadeOverlay != null)
            {
                yield return EaseUtility.Tween(0.14f, u =>
                {
                    Color c = LauncherPalette.UiFadeOverlay;
                    c.a = (1f - u) * 0.55f;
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
