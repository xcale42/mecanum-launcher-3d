using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LauncherSim
{
    public enum GameState
    {
        Running = 0,
        Paused = 1
    }

    /// <summary>
    /// Single owner of demonstrator state (Running / Paused), slow-motion timeScale,
    /// Mecanum omni-drive keyboard + UI input aggregation, and Attack/Defense mechanism controls.
    /// </summary>
    public class LauncherGameManager : MonoBehaviour
    {
        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private MecanumChassisController chassis;
        [SerializeField] private LauncherCameraController cameraController;
        [SerializeField] private LauncherAudio audioController;

        public event Action<GameState> OnStateChanged;
        public event Action OnTelemetryChanged;

        public GameState State => _state;
        public float SimSpeed => _simSpeed;
        public int ShotsFired => _shotsFired;
        public float LastDistanceCm => _lastDistanceCm;

        private static readonly float[] SpeedSteps = { 1.0f, 0.5f, 0.25f, 0.1f };
        private int _speedIndex = 0;
        private float _simSpeed = 1.0f;
        private float _baseFixedDeltaTime = 0.01f;

        private GameState _state = GameState.Running;
        private int _shotsFired;
        private float _lastDistanceCm;

        // Virtual UI drive pad inputs (OR'd with keyboard WASD / QE)
        private float _uiDriveX;
        private float _uiDriveY;
        private float _uiDriveR;
        private float _uiManualLower;
        private float _uiManualUpper;

        public void BindSceneRefs(
            LauncherMechanism mech,
            MecanumChassisController chas,
            LauncherCameraController cam,
            LauncherAudio audioCtrl)
        {
            mechanism = mech;
            chassis = chas;
            cameraController = cam;
            audioController = audioCtrl;
        }

        private void Awake()
        {
            Time.fixedDeltaTime = _baseFixedDeltaTime;
            Physics.gravity = new Vector3(0f, -45f, 0f);
        }

        private void OnEnable()
        {
            if (mechanism != null)
            {
                mechanism.OnBallLaunched += HandleBallLaunched;
                mechanism.OnMechanismStateChanged += NotifyTelemetry;
            }
        }

        private void OnDisable()
        {
            if (mechanism != null)
            {
                mechanism.OnBallLaunched -= HandleBallLaunched;
                mechanism.OnMechanismStateChanged -= NotifyTelemetry;
            }
        }

        private void Start()
        {
            SetState(GameState.Running);
        }

        public void SetUiDrive(float x, float y, float r)
        {
            _uiDriveX = Mathf.Clamp(x, -1f, 1f);
            _uiDriveY = Mathf.Clamp(y, -1f, 1f);
            _uiDriveR = Mathf.Clamp(r, -1f, 1f);
        }

        public void SetUiManualMotors(float lowerDir, float upperDir)
        {
            _uiManualLower = Mathf.Clamp(lowerDir, -1f, 1f);
            _uiManualUpper = Mathf.Clamp(upperDir, -1f, 1f);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f11Key.wasPressedThisFrame)
                    Screen.fullScreen = !Screen.fullScreen;

                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetState(_state == GameState.Paused ? GameState.Running : GameState.Paused);
                    return;
                }
            }

            if (_state != GameState.Running) return;

            // Aggregate Mecanum omni-drive input (WASD = forward/back/strafe, Q/E = rotate)
            float dx = _uiDriveX;
            float dy = _uiDriveY;
            float dr = _uiDriveR;
            float manLow = _uiManualLower;
            float manUp = _uiManualUpper;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) dy += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) dy -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dx += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dx -= 1f;
                if (kb.eKey.isPressed) dr += 1f;
                if (kb.qKey.isPressed) dr -= 1f;

                if (kb.digit1Key.isPressed) manLow = 1f;
                if (kb.digit2Key.isPressed) manUp = 1f;

                if (mechanism != null)
                {
                    if (kb.spaceKey.wasPressedThisFrame) mechanism.TriggerSingleFireCycle();
                    if (kb.fKey.wasPressedThisFrame)
                    {
                        mechanism.SetContinuousFire(!mechanism.ContinuousFireEnabled);
                        if (audioController != null) audioController.PlayUiClick();
                    }
                    if (kb.vKey.wasPressedThisFrame)
                    {
                        mechanism.SetDefenseOscillating(!mechanism.DefenseOscillating);
                        if (audioController != null) audioController.PlayUiClick();
                    }
                    if (kb.lKey.wasPressedThisFrame)
                    {
                        mechanism.SetLdrAutoFire(!mechanism.LdrAutoFireEnabled);
                        if (audioController != null) audioController.PlayUiClick();
                    }
                    if (kb.rKey.wasPressedThisFrame) mechanism.RefillMagazine();
                    if (kb.xKey.wasPressedThisFrame)
                    {
                        mechanism.SetCutaway(!mechanism.CutawayEnabled);
                        if (audioController != null) audioController.PlayUiClick();
                    }
                }

                if (kb.tKey.wasPressedThisFrame) CycleSimSpeed();
                if (kb.bKey.wasPressedThisFrame && chassis != null)
                {
                    chassis.SetChassisLocked(!chassis.ChassisLocked);
                    if (audioController != null) audioController.PlayUiClick();
                    NotifyTelemetry();
                }
                if (kb.gKey.wasPressedThisFrame) ResetRobotPose();

                if (cameraController != null)
                {
                    if (kb.f1Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.RobotOverview);
                    if (kb.f2Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.TopDownEccentricCam);
                    if (kb.f3Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.Photo1BaffleSide);
                    if (kb.f4Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.Photo3SpringSide);
                    if (kb.f5Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.Photo2RearMotors);
                }
            }

            if (chassis != null)
                chassis.SetDriveInput(dx, dy, dr);

            if (mechanism != null)
            {
                mechanism.SetManualLowerMotor(manLow);
                mechanism.SetManualUpperMotor(manUp);
            }
        }

        public void SetState(GameState next)
        {
            _state = next;
            bool paused = _state == GameState.Paused;
            if (audioController != null) audioController.SetPausedDuck(paused);
            ApplyTimeScale();
            OnStateChanged?.Invoke(_state);
            NotifyTelemetry();
        }

        public void CycleSimSpeed()
        {
            _speedIndex = (_speedIndex + 1) % SpeedSteps.Length;
            SetSimSpeed(SpeedSteps[_speedIndex]);
            if (audioController != null) audioController.PlayUiClick();
        }

        public void SetSimSpeed(float scale)
        {
            _simSpeed = Mathf.Clamp(scale, 0.1f, 1.0f);
            for (int i = 0; i < SpeedSteps.Length; i++)
                if (Mathf.Abs(SpeedSteps[i] - _simSpeed) < 0.02f) _speedIndex = i;
            ApplyTimeScale();
            NotifyTelemetry();
        }

        public void SelectCameraPreset(LauncherCameraController.CameraPreset preset)
        {
            if (cameraController != null)
                cameraController.ApplyPreset(preset, instant: false);
            if (audioController != null) audioController.PlayUiClick();
            NotifyTelemetry();
        }

        public void ToggleChassisLock()
        {
            if (chassis != null)
                chassis.SetChassisLocked(!chassis.ChassisLocked);
            if (audioController != null) audioController.PlayUiClick();
            NotifyTelemetry();
        }

        public void ResetRobotPose()
        {
            if (chassis != null) chassis.ResetPose();
            if (audioController != null) audioController.PlayUiClick();
            NotifyTelemetry();
        }

        public void ResetEntireDemo()
        {
            _shotsFired = 0;
            _lastDistanceCm = 0f;
            SetSimSpeed(1.0f);
            if (chassis != null)
            {
                chassis.SetChassisLocked(false);
                chassis.ResetPose();
            }
            if (mechanism != null) mechanism.ResetMechanism();
            SetState(GameState.Running);
            NotifyTelemetry();
        }

        public void QuitApplication()
        {
            if (audioController != null) audioController.PlayUiClick();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ApplyTimeScale()
        {
            if (_state == GameState.Paused)
            {
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = _simSpeed;
                Time.fixedDeltaTime = _baseFixedDeltaTime * _simSpeed;
            }
        }

        private void HandleBallLaunched(PingPongBall ball)
        {
            _shotsFired++;
            if (ball != null)
                ball.OnFirstFloorLanding += HandleBallLanding;
            NotifyTelemetry();
        }

        private void HandleBallLanding(PingPongBall ball, float distCm)
        {
            _lastDistanceCm = distCm;
            NotifyTelemetry();
        }

        private void NotifyTelemetry()
        {
            OnTelemetryChanged?.Invoke();
        }
    }
}
