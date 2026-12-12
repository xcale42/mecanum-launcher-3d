using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Ultra-minimal Single-Button UI:
    ///   - Live 3D viewport shows ONLY ONE crisp "設定" button in the top-right corner!
    ///   - All controls, camera presets, live telemetry, spring constant k slider, audio, and keyboard shortcuts
    ///     open cleanly inside the Settings Drawer when clicking "設定" or pressing Esc.
    ///   - Notice: Opening Settings does NOT have to freeze mechanism preview if user tweaks controls — or cleanly
    ///     toggles a right-side non-blocking drawer so users can click Fire/Defense/F1-F5 and watch the 3D robot live!
    /// </summary>
    public class LauncherUIController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private LauncherGameManager gameManager;
        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private MecanumChassisController chassis;
        [SerializeField] private LauncherCameraController cameraController;
        [SerializeField] private LauncherAudio audioController;

        [Header("Single On-Screen Settings Button + Slide-Over Drawer")]
        [SerializeField] private Button settingsToggleBtn;
        [SerializeField] private TextMeshProUGUI settingsToggleLabel;
        [SerializeField] private CanvasGroup settingsDrawerGroup;
        [SerializeField] private Image fadeOverlay;

        [Header("Live Telemetry Readout Inside Settings Drawer")]
        [SerializeField] private TextMeshProUGUI telemetrySummaryText;
        [SerializeField] private TextMeshProUGUI wheelRpmText;

        [Header("Mode & Mechanism Controls Inside Drawer")]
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
        [SerializeField] private Button ldrAutoBtn;
        [SerializeField] private Image ldrAutoBg;

        [Header("View & Simulation Controls Inside Drawer")]
        [SerializeField] private Button[] cameraPresetButtons;
        [SerializeField] private Image[] cameraPresetBgs;
        [SerializeField] private Button slowMoButton;
        [SerializeField] private TextMeshProUGUI slowMoLabel;
        [SerializeField] private Button cutawayButton;
        [SerializeField] private Image cutawayBg;
        [SerializeField] private Button lockChassisBtn;
        [SerializeField] private Image lockChassisBg;
        [SerializeField] private Button resetAllButton;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private Button quitButton;

        [Header("Spring Stiffness k & Audio Sliders")]
        [SerializeField] private Slider powerSlider;
        [SerializeField] private TextMeshProUGUI powerLabel;
        [SerializeField] private Slider masterVolSlider;
        [SerializeField] private Slider sfxVolSlider;
        [SerializeField] private Slider ambientVolSlider;

        private bool _drawerOpen;
        private Coroutine _drawerAnim;

        public bool IsDrawerOpen => _drawerOpen;

        public void BindReferences(
            LauncherGameManager gm,
            LauncherMechanism mech,
            MecanumChassisController chas,
            LauncherCameraController cam,
            LauncherAudio audioCtrl,
            Button toggleBtn, TextMeshProUGUI toggleLbl,
            CanvasGroup drawerGrp, Image fadeImg,
            TextMeshProUGUI telemTxt, TextMeshProUGUI rpmTxt,
            Button mAtkBtn, Image mAtkBg, Button mDefBtn, Image mDefBg,
            Button fSingle, Button fLoop, Image fLoopBg,
            Button refBtn, Button defBtn, Image defBg, Button ldrBtn, Image ldrBg,
            Button[] camBtns, Image[] camBgs,
            Button slowBtn, TextMeshProUGUI slowLbl,
            Button cutBtn, Image cutBg, Button lockBtn, Image lockBg,
            Button resAllBtn, Button fsBtn, Button qBtn,
            Slider pwrSl, TextMeshProUGUI pwrLbl,
            Slider masterSl, Slider sfxSl, Slider ambSl)
        {
            gameManager = gm;
            mechanism = mech;
            chassis = chas;
            cameraController = cam;
            audioController = audioCtrl;

            settingsToggleBtn = toggleBtn;
            settingsToggleLabel = toggleLbl;
            settingsDrawerGroup = drawerGrp;
            fadeOverlay = fadeImg;

            telemetrySummaryText = telemTxt;
            wheelRpmText = rpmTxt;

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
            ldrAutoBtn = ldrBtn;
            ldrAutoBg = ldrBg;

            cameraPresetButtons = camBtns;
            cameraPresetBgs = camBgs;
            slowMoButton = slowBtn;
            slowMoLabel = slowLbl;
            cutawayButton = cutBtn;
            cutawayBg = cutBg;
            lockChassisBtn = lockBtn;
            lockChassisBg = lockBg;
            resetAllButton = resAllBtn;
            fullscreenButton = fsBtn;
            quitButton = qBtn;

            powerSlider = pwrSl;
            powerLabel = pwrLbl;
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

            SetDrawerVisibleImmediate(false);
            RefreshButtonStates();
        }

        public void SetDrawerOpen(bool open)
        {
            if (_drawerOpen == open) return;
            _drawerOpen = open;
            if (settingsToggleLabel != null)
                settingsToggleLabel.text = _drawerOpen ? "關閉" : "設定";
            if (_drawerAnim != null) StopCoroutine(_drawerAnim);
            _drawerAnim = StartCoroutine(AnimateDrawer(_drawerOpen));
            RefreshButtonStates();
        }

        private void WireControls()
        {
            if (settingsToggleBtn != null)
                settingsToggleBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    SetDrawerOpen(!_drawerOpen);
                });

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

            if (ldrAutoBtn != null)
                ldrAutoBtn.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetLdrAutoFire(!mechanism.LdrAutoFireEnabled);
                });

            if (slowMoButton != null)
                slowMoButton.onClick.AddListener(() => { if (gameManager != null) gameManager.CycleSimSpeed(); });

            if (cutawayButton != null)
                cutawayButton.onClick.AddListener(() =>
                {
                    if (audioController != null) audioController.PlayUiClick();
                    if (mechanism != null) mechanism.SetCutaway(!mechanism.CutawayEnabled);
                });

            if (lockChassisBtn != null)
                lockChassisBtn.onClick.AddListener(() => { if (gameManager != null) gameManager.ToggleChassisLock(); });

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

            if (masterVolSlider != null)
                masterVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetMasterVolume(v); });
            if (sfxVolSlider != null)
                sfxVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetSfxVolume(v); });
            if (ambientVolSlider != null)
                ambientVolSlider.onValueChanged.AddListener(v => { if (audioController != null) audioController.SetAmbientVolume(v); });
        }

        private void Update()
        {
            if (!_drawerOpen) return;

            if (mechanism != null && telemetrySummaryText != null)
            {
                bool isAtk = mechanism.Mode == RobotOperationMode.Attack;
                if (isAtk)
                {
                    telemetrySummaryText.text = $"攻擊模式  |  40T {mechanism.CamAngleDeg:000}°  |  拉簧 {Mathf.RoundToInt(mechanism.SpringStretch01 * 100f)}%\n球桶 {mechanism.MagazineCount} 顆  |  {(mechanism.ChamberHasBall ? "發射位有球" : "補球中")}  |  LDR {(mechanism.LdrBallDetected ? "偵測" : "空")}";
                }
                else
                {
                    telemetrySummaryText.text = $"防守模式  |  四連桿位移 {mechanism.ShieldLiftCm:+0.0;-0.0;0.0} cm\n球桶：空倉搖動  |  連桿誤差 {mechanism.RigidRodErrorMm:0.00} mm";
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
                slowMoLabel.text = $"慢動作 {gameManager.SimSpeed:0.##}x [T]";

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
                powerLabel.text = $"彈簧常數 k：{Mathf.RoundToInt(mult * 100f)}%";
        }

        private void HandleStateChanged(GameState state)
        {
            // Pressing Esc toggles the live non-blocking Settings Drawer (keeping robot live & controllable!)
            if (state == GameState.Paused)
            {
                SetDrawerOpen(!_drawerOpen);
                if (gameManager != null) gameManager.SetState(GameState.Running);
            }
        }

        private IEnumerator AnimateDrawer(bool open)
        {
            if (settingsDrawerGroup == null) yield break;
            if (open)
            {
                settingsDrawerGroup.gameObject.SetActive(true);
                settingsDrawerGroup.interactable = true;
                settingsDrawerGroup.blocksRaycasts = true;
            }
            float startA = settingsDrawerGroup.alpha;
            float endA = open ? 1f : 0f;
            yield return EaseUtility.Tween(0.14f, u =>
            {
                settingsDrawerGroup.alpha = Mathf.Lerp(startA, endA, u);
            }, EaseUtility.OutCubic, unscaled: true);

            if (!open)
            {
                settingsDrawerGroup.interactable = false;
                settingsDrawerGroup.blocksRaycasts = false;
                settingsDrawerGroup.gameObject.SetActive(false);
            }
        }

        private void SetDrawerVisibleImmediate(bool open)
        {
            _drawerOpen = open;
            if (settingsToggleLabel != null)
                settingsToggleLabel.text = _drawerOpen ? "關閉" : "設定";
            if (settingsDrawerGroup == null) return;
            settingsDrawerGroup.alpha = open ? 1f : 0f;
            settingsDrawerGroup.interactable = open;
            settingsDrawerGroup.blocksRaycasts = open;
            settingsDrawerGroup.gameObject.SetActive(open);
        }
    }
}
