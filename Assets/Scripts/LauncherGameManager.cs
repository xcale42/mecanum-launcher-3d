using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LauncherSim
{
    public enum GameState
    {
        Title = 0,
        Playing = 1,
        Paused = 2
    }

    /// <summary>
    /// Single owner of simulation run state (Title / Playing / Paused), slow-motion time scale,
    /// scoring telemetry (shots, hits, score, best distance in cm), target resets, and keyboard bindings.
    /// </summary>
    public class LauncherGameManager : MonoBehaviour
    {
        [SerializeField] private LauncherMechanism mechanism;
        [SerializeField] private LauncherCameraController cameraController;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private TargetCup[] targetCups;
        [SerializeField] private ScoringZone[] scoringZones;

        public event Action<GameState> OnStateChanged;
        public event Action<int, Vector3> OnScorePopup;
        public event Action OnTelemetryChanged;

        public GameState State => _state;
        public int Score => _score;
        public int ShotsFired => _shotsFired;
        public int TargetsHit => _targetsHit;
        public float BestDistanceCm => _bestDistanceCm;
        public float LastDistanceCm => _lastDistanceCm;
        public float SimSpeed => _simSpeed;

        private static readonly float[] SpeedSteps = { 1.0f, 0.5f, 0.25f, 0.1f };
        private int _speedIndex = 0;
        private float _simSpeed = 1.0f;
        private float _baseFixedDeltaTime = 0.01f;

        private GameState _state = GameState.Title;
        private int _score;
        private int _shotsFired;
        private int _targetsHit;
        private float _bestDistanceCm;
        private float _lastDistanceCm;

        public void BindSceneRefs(
            LauncherMechanism mech,
            LauncherCameraController cam,
            LauncherAudio audioCtrl,
            TargetCup[] cups,
            ScoringZone[] zones)
        {
            mechanism = mech;
            cameraController = cam;
            audioController = audioCtrl;
            targetCups = cups;
            scoringZones = zones;
        }

        private void Awake()
        {
            Time.fixedDeltaTime = _baseFixedDeltaTime;
            Physics.gravity = new Vector3(0f, -34f, 0f);
        }

        private void OnEnable()
        {
            if (mechanism != null)
            {
                mechanism.OnBallLaunched += HandleBallLaunched;
                mechanism.OnBallFed += HandleMechanismChanged;
                mechanism.OnMagazineRefilled += HandleMechanismChanged;
            }
            if (targetCups != null)
            {
                foreach (var c in targetCups)
                    if (c != null) c.OnCupScored += HandleCupScored;
            }
            if (scoringZones != null)
            {
                foreach (var z in scoringZones)
                    if (z != null) z.OnZoneScored += HandleZoneScored;
            }
        }

        private void OnDisable()
        {
            if (mechanism != null)
            {
                mechanism.OnBallLaunched -= HandleBallLaunched;
                mechanism.OnBallFed -= HandleMechanismChanged;
                mechanism.OnMagazineRefilled -= HandleMechanismChanged;
            }
            if (targetCups != null)
            {
                foreach (var c in targetCups)
                    if (c != null) c.OnCupScored -= HandleCupScored;
            }
            if (scoringZones != null)
            {
                foreach (var z in scoringZones)
                    if (z != null) z.OnZoneScored -= HandleZoneScored;
            }
        }

        private void Start()
        {
            SetState(GameState.Title);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f11Key.wasPressedThisFrame)
            {
                Screen.fullScreen = !Screen.fullScreen;
            }

            if (_state == GameState.Title)
            {
                if (kb.anyKey.wasPressedThisFrame)
                {
                    StartPlay();
                }
                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetState(_state == GameState.Paused ? GameState.Playing : GameState.Paused);
                return;
            }

            if (_state != GameState.Playing || mechanism == null) return;

            // Core launcher controls
            if (kb.spaceKey.wasPressedThisFrame)
            {
                mechanism.TriggerFireCycle();
            }
            if (kb.fKey.wasPressedThisFrame)
            {
                mechanism.TriggerFeedCycle();
            }
            if (kb.eKey.wasPressedThisFrame)
            {
                mechanism.TriggerAutoFeedAndFire();
            }
            if (kb.cKey.wasPressedThisFrame)
            {
                mechanism.SetRapidFire(!mechanism.RapidFireEnabled);
                if (audioController != null) audioController.PlayUiClick();
            }
            if (kb.rKey.wasPressedThisFrame)
            {
                mechanism.RefillMagazine();
            }
            if (kb.tKey.wasPressedThisFrame)
            {
                CycleSimSpeed();
            }
            if (kb.xKey.wasPressedThisFrame)
            {
                mechanism.SetCutaway(!mechanism.CutawayEnabled);
                if (audioController != null) audioController.PlayUiClick();
            }
            if (kb.gKey.wasPressedThisFrame)
            {
                ResetTargets();
            }

            // Direct manual dual-motor jog keys (hold 1 = lower motor, hold 2 = upper motor)
            mechanism.SetManualLowerMotor(kb.digit1Key.isPressed ? 1f : 0f);
            mechanism.SetManualUpperMotor(kb.digit2Key.isPressed ? 1f : 0f);

            // Camera View Presets (F1..F5)
            if (cameraController != null)
            {
                if (kb.f1Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.Overview);
                if (kb.f2Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.RightGearsPhoto1);
                if (kb.f3Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.LeftSpringPhoto3);
                if (kb.f4Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.RearChutePhoto2);
                if (kb.f5Key.wasPressedThisFrame) SelectCameraPreset(LauncherCameraController.CameraPreset.TargetRange);
            }
        }

        public void StartPlay()
        {
            if (audioController != null) audioController.PlayUiClick();
            SetState(GameState.Playing);
        }

        public void SetState(GameState next)
        {
            _state = next;
            bool paused = _state == GameState.Paused;

            if (cameraController != null)
            {
                cameraController.SetIdleOrbit(_state == GameState.Title);
                if (_state == GameState.Playing)
                    cameraController.ApplyPreset(LauncherCameraController.CameraPreset.Overview, instant: false);
            }

            if (audioController != null)
                audioController.SetPausedDuck(paused);

            ApplyTimeScale();
            OnStateChanged?.Invoke(_state);
            OnTelemetryChanged?.Invoke();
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
            {
                if (Mathf.Abs(SpeedSteps[i] - _simSpeed) < 0.02f) _speedIndex = i;
            }
            ApplyTimeScale();
            OnTelemetryChanged?.Invoke();
        }

        public void SelectCameraPreset(LauncherCameraController.CameraPreset preset)
        {
            if (cameraController != null)
                cameraController.ApplyPreset(preset, instant: false);
            if (audioController != null)
                audioController.PlayUiClick();
            OnTelemetryChanged?.Invoke();
        }

        public void ResetTargets()
        {
            if (targetCups != null)
            {
                foreach (var c in targetCups)
                    if (c != null) c.ResetCup();
            }
            if (scoringZones != null)
            {
                foreach (var z in scoringZones)
                    if (z != null) z.ResetZone();
            }
            if (audioController != null) audioController.PlayUiClick();
            OnTelemetryChanged?.Invoke();
        }

        public void ResetEntireSimulation()
        {
            _score = 0;
            _shotsFired = 0;
            _targetsHit = 0;
            _bestDistanceCm = 0f;
            _lastDistanceCm = 0f;
            SetSimSpeed(1.0f);

            if (mechanism != null) mechanism.ResetMechanism();
            ResetTargets();
            SetState(GameState.Playing);
            OnTelemetryChanged?.Invoke();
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
                ball.OnFirstTableLanding += HandleBallLanding;
            OnTelemetryChanged?.Invoke();
        }

        private void HandleBallLanding(PingPongBall ball, float distCm)
        {
            _lastDistanceCm = distCm;
            if (distCm > _bestDistanceCm) _bestDistanceCm = distCm;
            OnTelemetryChanged?.Invoke();
        }

        private void HandleMechanismChanged()
        {
            OnTelemetryChanged?.Invoke();
        }

        private void HandleCupScored(TargetCup cup, int points, Vector3 worldPos)
        {
            _score += points;
            _targetsHit++;
            OnScorePopup?.Invoke(points, worldPos);
            OnTelemetryChanged?.Invoke();
        }

        private void HandleZoneScored(ScoringZone zone, int points, Vector3 worldPos)
        {
            _score += points;
            OnScorePopup?.Invoke(points, worldPos);
            OnTelemetryChanged?.Invoke();
        }
    }
}
