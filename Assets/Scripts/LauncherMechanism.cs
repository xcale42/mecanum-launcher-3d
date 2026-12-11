using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace LauncherSim
{
    public enum RobotOperationMode
    {
        Attack = 0,  // Balls loaded in blue hopper, lower motor drives compound-bow eccentric 40T gears to launch toward +Z
        Defense = 1  // Hopper empty, upper motor drives crank + black/blue parallelogram linkage to oscillate blue shield up/down
    }

    /// <summary>
    /// Faithfully simulates the user's Team 14 dual-motor Attack & Defense LEGO Technic mechanism:
    ///   - ATTACK (Lower horizontal yellow TT motor / PIN_FIRE):
    ///       Brown gear -> pinion -> horizontal Z-axis worm gear -> 90-deg mesh to HORIZONTAL bottom 40T gear (spinning CW)
    ///       -> eccentric top 40T compound-bow cam + red center pin pushes the red Technic striker rod backward,
    ///          stretching the coiled steel tension spring -> at cam drop-off, spring snaps red arm forward toward +Z
    ///          (the rear of Photo 1 / 20261211_152453.jpg), launching the gravity-fed white ping-pong ball!
    ///   - DEFENSE (Upper vertical yellow TT motor / PIN_DEFEND):
    ///       Separate from attack (hopper unloaded). White taped 36T gear -> gray 24T spur gear -> coaxial spoked crank wheel
    ///       -> vertical black connecting rod -> black & blue 4-bar parallelogram linkage oscillating the ENTIRE
    ///          blue corrugated defense shield + attached ball hopper smoothly UP and DOWN while keeping it upright!
    /// </summary>
    public class LauncherMechanism : MonoBehaviour
    {
        [Header("Prefabs & Audio/VFX")]
        [SerializeField] private GameObject ballPrefab;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private LauncherVfx vfxController;
        [SerializeField] private CinemachineImpulseSource fireImpulseSource;

        [Header("Lower Attack Drivetrain (Horizontal Compound-Bow Eccentric 40T Cam)")]
        [SerializeField] private Transform lowerBrownGearTransform;
        [SerializeField] private Transform wormPinionTransform;
        [SerializeField] private Transform wormGearTransform;
        [SerializeField] private Transform gear40BottomPivot;     // Spins CW (+Y) around vertical axle
        [SerializeField] private Transform redStrikerPivot;       // Horizontal striker arm + cam follower rod rotating in XZ plane
        [SerializeField] private DynamicCoilSpring coilSpring;    // Green spring in user diagram stretching in XZ plane

        [Header("Upper Defense Drivetrain (4-Bar Parallelogram Shield Oscillator)")]
        [SerializeField] private Transform upperWhiteCamTransform;
        [SerializeField] private Transform upperGrayGearTransform;
        [SerializeField] private Transform upperSpokedWheelTransform;
        [SerializeField] private Transform upperCrankPinTransform;
        [SerializeField] private Transform blackParallelogramPivot;
        [SerializeField] private Transform blueParallelogramPivot;
        [SerializeField] private Transform blueRockerPinTransform;
        [SerializeField] private Transform blackConnectingRodTransform;
        [SerializeField] private Transform defenseShieldAssembly; // Blue corrugated defense shield + taped vertical hopper!

        [Header("Ball Hopper, Cradle, LDR Sensor & Launch Exit (+Z = Photo 1 Rear)")]
        [SerializeField] private Transform magazineStackOrigin;
        [SerializeField] private Transform chamberRestPoint;
        [SerializeField] private Transform muzzleExitPoint;
        [SerializeField] private Renderer ldrIndicatorRenderer;
        [SerializeField] private Renderer[] cutawayWallRenderers;
        [SerializeField] private Material opaqueBlueMaterial;
        [SerializeField] private Material xrayBlueMaterial;

        [Header("Mechanical Geometry Parameters")]
        [SerializeField] private int maxMagazineCapacity = 4;
        [SerializeField] private float camReleaseAngleDeg = 232f;     // Drop-off angle on eccentric 40T cam
        [SerializeField] private float strikerDrawAngleDeg = 32f;     // Max angular draw pulling back against spring
        [SerializeField] private float camCyclesPerSecond = 0.72f;    // 40T gear rev/s during active firing
        [SerializeField] private float wormReductionRatio = 12f;      // Worm spins 12x faster than 40T gear
        [SerializeField] private float parallelogramArmLength = 0.54f;
        [SerializeField] private float parallelogramBaseDeg = -18f;
        [SerializeField] private float parallelogramSwingDeg = 24f;
        [SerializeField] private float baseLaunchSpeed = 12.6f;
        [SerializeField] private float launchElevationDeg = 9.5f;

        public event Action<PingPongBall> OnBallLaunched;
        public event Action OnMechanismStateChanged;

        // Public Telemetry
        public RobotOperationMode Mode => _mode;
        public float SpringStretch01 => Mathf.Clamp01(_draw01);
        public float CamAngleDeg => Mathf.Repeat(_gear40CwDeg, 360f);
        public float UpperCrankAngleDeg => Mathf.Repeat(_upperCrankDeg, 360f);
        public float ShieldLiftCm => _currentShieldDy * 10f;
        public int MagazineCount => _magazineBalls.Count;
        public int MaxMagazineCapacity => maxMagazineCapacity;
        public bool ChamberHasBall => _chamberBall != null && !_chamberBall.IsLaunched;
        public bool LdrBallDetected => ChamberHasBall;
        public bool LdrAutoFireEnabled => _ldrAutoFire;
        public bool ContinuousFireEnabled => _continuousFire;
        public bool DefenseOscillating => _defenseOscillating;
        public bool CutawayEnabled => _cutawayEnabled;
        public float LaunchPowerMultiplier => _launchPower;
        public float LowerMotorRpm => _lowerMotorRpm;
        public float UpperMotorRpm => _upperMotorRpm;
        public float WormAngleDeg => _wormAngleDeg;

        private RobotOperationMode _mode = RobotOperationMode.Attack;

        // Lower attack state
        private bool _singleCycleActive;
        private bool _continuousFire;
        private bool _ldrAutoFire;
        private float _ldrHoldTimer;
        private float _manualLowerDir;
        private float _gear40CwDeg;       // Cumulative CW rotation of bottom 40T gear
        private float _wormAngleDeg;
        private float _draw01;            // 0 = striker forward at rest, 1 = striker fully drawn back
        private float _snapBouncePhase;
        private bool _isSnapping;
        private float _snapTimer;
        private float _lastRatchetDraw;
        private float _lowerMotorRpm;
        private float _launchPower = 1.0f;

        // Upper defense state
        private bool _defenseOscillating;
        private float _manualUpperDir;
        private float _upperCrankDeg;
        private float _upperMotorRpm;
        private float _currentShieldDy;

        private bool _cutawayEnabled;

        // Base poses cached from scene build
        private Quaternion _strikerBaseRot;
        private Vector3 _shieldBaseLocalPos;
        private Quaternion _blackBarBaseRot;
        private Quaternion _blueBarBaseRot;
        private bool _posesCached;

        // Balls (Attack mode only)
        private readonly List<GameObject> _magazineBalls = new List<GameObject>();
        private PingPongBall _chamberBall;
        private Transform _chamberDroppingBall;
        private Vector3 _chamberDropStartLocalPos;
        private float _chamberDropT;
        private float _chamberRefillDelay;

        private MaterialPropertyBlock _ldrMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public void BindParts(
            GameObject ballPref,
            LauncherAudio audioCtrl,
            LauncherVfx vfxCtrl,
            CinemachineImpulseSource impulse,
            Transform brownGear,
            Transform wormPinion,
            Transform wormGear,
            Transform gear40Bottom,
            Transform strikerPiv,
            DynamicCoilSpring spring,
            Transform upperWhiteCam,
            Transform upperGrayGear,
            Transform spokedWheel,
            Transform crankPin,
            Transform blackBarPiv,
            Transform blueBarPiv,
            Transform bluePin,
            Transform connectingRod,
            Transform shieldAsm,
            Transform magOrigin,
            Transform chamberPt,
            Transform muzzlePt,
            Renderer ldrLed,
            Renderer[] cutawayWalls,
            Material opaqueBlue,
            Material xrayBlue)
        {
            ballPrefab = ballPref;
            audioController = audioCtrl;
            vfxController = vfxCtrl;
            fireImpulseSource = impulse;

            lowerBrownGearTransform = brownGear;
            wormPinionTransform = wormPinion;
            wormGearTransform = wormGear;
            gear40BottomPivot = gear40Bottom;
            redStrikerPivot = strikerPiv;
            coilSpring = spring;

            upperWhiteCamTransform = upperWhiteCam;
            upperGrayGearTransform = upperGrayGear;
            upperSpokedWheelTransform = spokedWheel;
            upperCrankPinTransform = crankPin;
            blackParallelogramPivot = blackBarPiv;
            blueParallelogramPivot = blueBarPiv;
            blueRockerPinTransform = bluePin;
            blackConnectingRodTransform = connectingRod;
            defenseShieldAssembly = shieldAsm;

            magazineStackOrigin = magOrigin;
            chamberRestPoint = chamberPt;
            muzzleExitPoint = muzzlePt;
            ldrIndicatorRenderer = ldrLed;
            cutawayWallRenderers = cutawayWalls;
            opaqueBlueMaterial = opaqueBlue;
            xrayBlueMaterial = xrayBlue;
        }

        private void Awake()
        {
            _ldrMpb = new MaterialPropertyBlock();
            CacheBasePoses();
        }

        private void Start()
        {
            CacheBasePoses();
            SetOperationMode(RobotOperationMode.Attack, silent: true);
        }

        private void CacheBasePoses()
        {
            if (_posesCached) return;
            _posesCached = true;
            if (redStrikerPivot != null) _strikerBaseRot = redStrikerPivot.localRotation;
            if (defenseShieldAssembly != null) _shieldBaseLocalPos = defenseShieldAssembly.localPosition;
            if (blackParallelogramPivot != null) _blackBarBaseRot = blackParallelogramPivot.localRotation;
            if (blueParallelogramPivot != null) _blueBarBaseRot = blueParallelogramPivot.localRotation;
        }

        // -------------------- Mode & Public Controls --------------------

        public void SetOperationMode(RobotOperationMode mode, bool silent = false)
        {
            _mode = mode;

            if (_mode == RobotOperationMode.Attack)
            {
                // Stop defense oscillation and return blue shield smoothly to home alignment over launch cradle
                _defenseOscillating = false;
                _manualUpperDir = 0f;
                _upperCrankDeg = 0f;

                RefillMagazine(silent: true);
                if (!ChamberHasBall && _chamberDroppingBall == null)
                    DropNextBallByGravity(instant: true);
            }
            else
            {
                // Defense mode: Attack & Defense are separate; unload balls and oscillate shield up/down!
                _singleCycleActive = false;
                _continuousFire = false;
                _ldrAutoFire = false;
                _manualLowerDir = 0f;
                UnloadHopperAndChamber();
                _defenseOscillating = true;
            }

            ApplyAllKinematics();
            if (!silent && audioController != null) audioController.PlayUiClick();
            OnMechanismStateChanged?.Invoke();
        }

        public void TriggerSingleFireCycle()
        {
            if (_mode != RobotOperationMode.Attack)
                SetOperationMode(RobotOperationMode.Attack, silent: true);

            if (!ChamberHasBall && _chamberDroppingBall == null && _magazineBalls.Count > 0)
                DropNextBallByGravity(instant: false);

            _singleCycleActive = true;
            OnMechanismStateChanged?.Invoke();
        }

        public void SetContinuousFire(bool enabled)
        {
            if (enabled && _mode != RobotOperationMode.Attack)
                SetOperationMode(RobotOperationMode.Attack, silent: true);
            _continuousFire = enabled;
            if (!enabled) _singleCycleActive = false;
            OnMechanismStateChanged?.Invoke();
        }

        public void SetLdrAutoFire(bool enabled)
        {
            if (enabled && _mode != RobotOperationMode.Attack)
                SetOperationMode(RobotOperationMode.Attack, silent: true);
            _ldrAutoFire = enabled;
            _ldrHoldTimer = 0f;
            OnMechanismStateChanged?.Invoke();
        }

        public void SetDefenseOscillating(bool enabled)
        {
            if (enabled && _mode != RobotOperationMode.Defense)
            {
                SetOperationMode(RobotOperationMode.Defense, silent: true);
            }
            else
            {
                _defenseOscillating = enabled;
            }
            OnMechanismStateChanged?.Invoke();
        }

        public void SetManualLowerMotor(float dir) => _manualLowerDir = Mathf.Clamp(dir, -1f, 1f);
        public void SetManualUpperMotor(float dir) => _manualUpperDir = Mathf.Clamp(dir, -1f, 1f);
        public void SetLaunchPower(float mult) => _launchPower = Mathf.Clamp(mult, 0.6f, 1.4f);

        public void SetCutaway(bool enabled)
        {
            _cutawayEnabled = enabled;
            if (cutawayWallRenderers == null) return;
            Material mat = _cutawayEnabled ? xrayBlueMaterial : opaqueBlueMaterial;
            if (mat == null) return;
            foreach (var r in cutawayWallRenderers)
                if (r != null) r.sharedMaterial = mat;
            OnMechanismStateChanged?.Invoke();
        }

        public void RefillMagazine(bool silent = false)
        {
            if (_mode == RobotOperationMode.Defense)
                SetOperationMode(RobotOperationMode.Attack, silent: true);

            if (ballPrefab == null || magazineStackOrigin == null) return;
            int added = 0;
            while (_magazineBalls.Count < maxMagazineCapacity)
            {
                GameObject ball = Instantiate(ballPrefab, magazineStackOrigin);
                ball.name = $"HopperBall_{_magazineBalls.Count + 1}";
                var rb = ball.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.detectCollisions = false;
                }
                int idx = _magazineBalls.Count;
                ball.transform.localPosition = new Vector3(0f, idx * 0.405f + 0.12f, 0f);
                _magazineBalls.Add(ball);
                added++;
            }

            if (!ChamberHasBall && _chamberDroppingBall == null)
                DropNextBallByGravity(instant: silent);

            if (added > 0 && !silent && audioController != null)
                audioController.PlayFeedDrop();

            OnMechanismStateChanged?.Invoke();
        }

        public void ResetMechanism()
        {
            _singleCycleActive = false;
            _continuousFire = false;
            _ldrAutoFire = false;
            _defenseOscillating = false;
            _manualLowerDir = 0f;
            _manualUpperDir = 0f;
            _gear40CwDeg = 0f;
            _wormAngleDeg = 0f;
            _draw01 = 0f;
            _isSnapping = false;
            _upperCrankDeg = 0f;

            // Clear launched loose balls
            var allBalls = FindObjectsByType<PingPongBall>(FindObjectsSortMode.None);
            foreach (var b in allBalls)
                if (b != null) Destroy(b.gameObject);
            _magazineBalls.Clear();
            _chamberBall = null;
            _chamberDroppingBall = null;

            SetOperationMode(RobotOperationMode.Attack, silent: true);
        }

        private void UnloadHopperAndChamber()
        {
            for (int i = 0; i < _magazineBalls.Count; i++)
                if (_magazineBalls[i] != null) Destroy(_magazineBalls[i]);
            _magazineBalls.Clear();

            if (_chamberBall != null && !_chamberBall.IsLaunched)
            {
                Destroy(_chamberBall.gameObject);
                _chamberBall = null;
            }
            if (_chamberDroppingBall != null)
            {
                Destroy(_chamberDroppingBall.gameObject);
                _chamberDroppingBall = null;
            }
        }

        // -------------------- Real-Time Kinematics & Physics --------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                if (audioController != null) audioController.UpdateMotorLoops(0f, 0f, 0f);
                return;
            }

            UpdateAttackEccentricCam(dt);
            UpdateDefenseParallelogram(dt);
            UpdateGravityBallFeed(dt);
            ApplyAllKinematics();
            UpdateLdrIndicator();

            if (audioController != null)
                audioController.UpdateMotorLoops(_lowerMotorRpm / 180f, _upperMotorRpm / 160f, Time.timeScale);
        }

        private void UpdateAttackEccentricCam(float dt)
        {
            _lowerMotorRpm = 0f;

            // Optional LDR GPIO-34 auto-fire simulation (just like mecanum.ino!)
            if (_ldrAutoFire && _mode == RobotOperationMode.Attack && ChamberHasBall && !_singleCycleActive && !_continuousFire)
            {
                _ldrHoldTimer += dt;
                if (_ldrHoldTimer >= 0.25f)
                {
                    _ldrHoldTimer = 0f;
                    _singleCycleActive = true;
                }
            }
            else if (!ChamberHasBall)
            {
                _ldrHoldTimer = 0f;
            }

            float motorDrive = 0f;
            if (Mathf.Abs(_manualLowerDir) > 0.01f)
            {
                motorDrive = _manualLowerDir;
            }
            else if (_continuousFire || _singleCycleActive)
            {
                motorDrive = 1f;
            }

            float prevMod = Mathf.Repeat(_gear40CwDeg, 360f);

            if (Mathf.Abs(motorDrive) > 0.01f)
            {
                float dCamDeg = motorDrive * (camCyclesPerSecond * 360f) * dt;
                _gear40CwDeg += dCamDeg;
                _wormAngleDeg += dCamDeg * wormReductionRatio;
                _lowerMotorRpm = 175f * motorDrive;
            }

            float curMod = Mathf.Repeat(_gear40CwDeg, 360f);

            // Detect eccentric compound-bow drop-off crossing camReleaseAngleDeg!
            bool crossedDropOff = motorDrive > 0f && prevMod < camReleaseAngleDeg && curMod >= camReleaseAngleDeg;
            // Detect end of single-shot full 360 revolution back to 0 deg home
            bool finishedFullRev = _singleCycleActive && !_continuousFire && motorDrive > 0f && prevMod > 290f && curMod < 60f;
            if (finishedFullRev)
            {
                _singleCycleActive = false;
                _gear40CwDeg = Mathf.Floor(_gear40CwDeg / 360f) * 360f;
                curMod = 0f;
            }

            if (crossedDropOff)
            {
                BeginSpringSnapRelease();
            }

            if (_isSnapping)
            {
                const float snapDur = 0.055f;
                const float bounceDur = 0.22f;
                _snapTimer += dt;
                if (_snapTimer <= snapDur)
                {
                    float u = _snapTimer / snapDur;
                    _draw01 = 1f - u * u;
                    if (u >= 0.85f && ChamberHasBall)
                    {
                        LaunchChamberedBallTowardPlusZ();
                    }
                }
                else if (_snapTimer <= snapDur + bounceDur)
                {
                    if (ChamberHasBall) LaunchChamberedBallTowardPlusZ();
                    float u = (_snapTimer - snapDur) / bounceDur;
                    _snapBouncePhase = Mathf.Sin(u * Mathf.PI * 2.5f) * 0.11f * (1f - u);
                    _draw01 = _snapBouncePhase;
                }
                else
                {
                    _isSnapping = false;
                    _draw01 = 0f;
                    _lastRatchetDraw = 0f;
                }
            }
            else
            {
                // Compound-bow eccentric cam draw curve (0 deg -> camReleaseAngleDeg):
                // Smoothly draws red striker rod backward as bottom 40T rotates CW & eccentric top 40T pushes lever!
                if (curMod < camReleaseAngleDeg)
                {
                    float u = curMod / camReleaseAngleDeg;
                    // Compound-bow cam mechanical profile: smooth S-curve build up to full draw
                    float camDraw = 0.5f - 0.5f * Mathf.Cos(u * Mathf.PI);
                    _draw01 = camDraw;

                    if (motorDrive > 0f && _draw01 - _lastRatchetDraw >= 0.25f)
                    {
                        _lastRatchetDraw = _draw01;
                        if (audioController != null) audioController.PlaySpringTick(_draw01);
                    }
                }
                else
                {
                    // After drop-off until next revolution re-engagement, striker rests forward at 0
                    _draw01 = Mathf.MoveTowards(_draw01, 0f, dt * 8f);
                }
            }
        }

        private void BeginSpringSnapRelease()
        {
            _isSnapping = true;
            _snapTimer = 0f;
            if (audioController != null)
                audioController.PlayStrikerFire(Mathf.InverseLerp(0.6f, 1.4f, _launchPower));
            if (fireImpulseSource != null)
                fireImpulseSource.GenerateImpulse(new Vector3(0f, -0.04f, -0.07f) * _launchPower);
            if (vfxController != null && muzzleExitPoint != null)
                vfxController.EmitMuzzleSnap(muzzleExitPoint.position, muzzleExitPoint.forward);
        }

        private void LaunchChamberedBallTowardPlusZ()
        {
            if (_chamberBall == null || _chamberBall.IsLaunched) return;

            PingPongBall ball = _chamberBall;
            _chamberBall = null;
            _chamberRefillDelay = 0.26f; // Next ball drops by gravity once striker clears cradle

            ball.transform.SetParent(null, worldPositionStays: true);
            if (muzzleExitPoint != null)
                ball.transform.position = muzzleExitPoint.position;

            Rigidbody rb = ball.Body;
            rb.isKinematic = false;
            rb.detectCollisions = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            // Launch straight toward local +Z ("20261211_152453.jpg 的後方" = Robot Forward!)
            float elevRad = launchElevationDeg * Mathf.Deg2Rad;
            float yawSpread = UnityEngine.Random.Range(-1.4f, 1.4f) * Mathf.Deg2Rad;
            Vector3 localDir = new Vector3(
                Mathf.Sin(yawSpread),
                Mathf.Sin(elevRad),
                Mathf.Cos(elevRad) * Mathf.Cos(yawSpread)).normalized;

            Vector3 worldDir = transform.TransformDirection(localDir);
            float speed = baseLaunchSpeed * _launchPower * UnityEngine.Random.Range(0.98f, 1.02f);

            rb.linearVelocity = worldDir * speed;
            rb.angularVelocity = transform.TransformDirection(new Vector3(-16f * _launchPower, 0f, 0f));

            ball.Initialize(audioController, vfxController);
            ball.MarkLaunched(muzzleExitPoint != null ? muzzleExitPoint.position : transform.position, transform.forward);
            OnBallLaunched?.Invoke(ball);
            OnMechanismStateChanged?.Invoke();
        }

        private void UpdateDefenseParallelogram(float dt)
        {
            _upperMotorRpm = 0f;

            float upperDrive = 0f;
            if (Mathf.Abs(_manualUpperDir) > 0.01f)
            {
                upperDrive = _manualUpperDir;
            }
            else if (_defenseOscillating)
            {
                upperDrive = 1f;
            }

            if (Mathf.Abs(upperDrive) > 0.01f)
            {
                // ~1.35 full oscillations/sec at normal speed so defense wave looks super lively!
                _upperCrankDeg += upperDrive * 485f * dt;
                _upperMotorRpm = 152f * upperDrive;
            }
            else if (_mode == RobotOperationMode.Attack)
            {
                // Smoothly settle crank angle back to nearest neutral multiple of 360 so blue hopper aligns with launch cradle
                float mod = Mathf.Repeat(_upperCrankDeg, 360f);
                if (mod > 180f) mod -= 360f;
                if (Mathf.Abs(mod) > 0.5f)
                {
                    float step = Mathf.MoveTowards(mod, 0f, 360f * dt);
                    _upperCrankDeg += (step - mod);
                }
            }
        }

        private void UpdateGravityBallFeed(float dt)
        {
            if (_mode != RobotOperationMode.Attack) return;

            if (_chamberRefillDelay > 0f)
                _chamberRefillDelay -= dt;

            // Gravity-drop next ball into launch cradle once striker is clear and cradle is empty
            if (!ChamberHasBall && _chamberDroppingBall == null && _chamberRefillDelay <= 0f && _magazineBalls.Count > 0 && !_isSnapping)
            {
                DropNextBallByGravity(instant: false);
            }

            if (_chamberDroppingBall != null && chamberRestPoint != null)
            {
                _chamberDropT += dt / 0.22f;
                float u = Mathf.Clamp01(_chamberDropT);
                float yCurve = u < 0.78f
                    ? (u / 0.78f) * (u / 0.78f)
                    : 1f - Mathf.Sin(((u - 0.78f) / 0.22f) * Mathf.PI) * 0.12f;

                Vector3 targetLocal = chamberRestPoint.localPosition;
                Vector3 pos = Vector3.Lerp(_chamberDropStartLocalPos, targetLocal, u);
                pos.y = Mathf.Lerp(_chamberDropStartLocalPos.y, targetLocal.y, yCurve);
                _chamberDroppingBall.localPosition = pos;

                if (u >= 1f)
                {
                    _chamberDroppingBall.SetParent(chamberRestPoint, false);
                    _chamberDroppingBall.localPosition = Vector3.zero;
                    _chamberDroppingBall = null;
                    OnMechanismStateChanged?.Invoke();
                }
            }

            for (int i = 0; i < _magazineBalls.Count; i++)
            {
                GameObject b = _magazineBalls[i];
                if (b == null) continue;
                Vector3 target = new Vector3(0f, i * 0.405f + 0.12f, 0f);
                b.transform.localPosition = Vector3.MoveTowards(b.transform.localPosition, target, dt * 3.8f);
            }
        }

        private void DropNextBallByGravity(bool instant)
        {
            if (ChamberHasBall || _chamberDroppingBall != null || _magazineBalls.Count == 0 || chamberRestPoint == null) return;

            GameObject ballGo = _magazineBalls[0];
            _magazineBalls.RemoveAt(0);
            ballGo.name = "ChamberedPingPongBall";

            var ball = ballGo.GetComponent<PingPongBall>();
            if (ball == null) ball = ballGo.AddComponent<PingPongBall>();
            ball.Initialize(audioController, vfxController);
            _chamberBall = ball;

            if (instant)
            {
                ballGo.transform.SetParent(chamberRestPoint, false);
                ballGo.transform.localPosition = Vector3.zero;
            }
            else
            {
                ballGo.transform.SetParent(transform, worldPositionStays: true);
                _chamberDroppingBall = ballGo.transform;
                _chamberDropStartLocalPos = ballGo.transform.localPosition;
                _chamberDropT = 0f;
                if (audioController != null) audioController.PlayFeedDrop();
            }
        }

        private void ApplyAllKinematics()
        {
            // --- 1. LOWER ATTACK DRIVETRAIN (Compound-Bow Eccentric Horizontal 40T Cam!) ---
            if (lowerBrownGearTransform != null)
                lowerBrownGearTransform.localRotation = Quaternion.Euler(0f, 0f, -_wormAngleDeg * 0.45f);
            if (wormPinionTransform != null)
                wormPinionTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            // Worm gear lies along horizontal Z axis!
            if (wormGearTransform != null)
                wormGearTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            // Bottom 40T gear lies HORIZONTAL in XZ plane and spins CLOCKWISE (+Y)!
            // Eccentric top 40T gear is a child of gear40BottomPivot so it orbits eccentrically like a compound bow cam!
            if (gear40BottomPivot != null)
                gear40BottomPivot.localRotation = Quaternion.Euler(0f, _gear40CwDeg, 0f);

            // Red striker arm swings horizontally in XZ plane:
            // +Y rotation pulls striker arm BACKWARD toward -Z (stretching the steel spring);
            // 0 deg = snapped forward toward +Z (Photo 1 rear exit)!
            if (redStrikerPivot != null)
                redStrikerPivot.localRotation = _strikerBaseRot * Quaternion.Euler(0f, _draw01 * strikerDrawAngleDeg, 0f);

            if (coilSpring != null)
                coilSpring.RebuildNow();

            // --- 2. UPPER DEFENSE DRIVETRAIN (True 4-Bar Parallelogram Shield Oscillation!) ---
            if (upperWhiteCamTransform != null)
                upperWhiteCamTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCrankDeg * 0.65f);
            if (upperGrayGearTransform != null)
                upperGrayGearTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCrankDeg);
            if (upperSpokedWheelTransform != null)
                upperSpokedWheelTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCrankDeg);

            float deltaDeg = Mathf.Sin(_upperCrankDeg * Mathf.Deg2Rad) * parallelogramSwingDeg;
            float theta0Rad = parallelogramBaseDeg * Mathf.Deg2Rad;
            float thetaRad = (parallelogramBaseDeg + deltaDeg) * Mathf.Deg2Rad;

            if (blackParallelogramPivot != null)
                blackParallelogramPivot.localRotation = _blackBarBaseRot * Quaternion.Euler(0f, 0f, deltaDeg);
            if (blueParallelogramPivot != null)
                blueParallelogramPivot.localRotation = _blueBarBaseRot * Quaternion.Euler(0f, 0f, deltaDeg);

            // Exact parallelogram coupler translation: stays 100% upright while rocking UP & DOWN!
            float dx = parallelogramArmLength * (Mathf.Cos(thetaRad) - Mathf.Cos(theta0Rad));
            float dy = parallelogramArmLength * (Mathf.Sin(thetaRad) - Mathf.Sin(theta0Rad));
            _currentShieldDy = dy;

            if (defenseShieldAssembly != null)
                defenseShieldAssembly.localPosition = _shieldBaseLocalPos + new Vector3(dx, dy, 0f);

            // Keep black vertical connecting rod accurately pinned between spoked crank pin <-> blue parallelogram pin!
            if (blackConnectingRodTransform != null && upperCrankPinTransform != null && blueRockerPinTransform != null)
            {
                Vector3 bottom = upperCrankPinTransform.position;
                Vector3 top = blueRockerPinTransform.position;
                Vector3 diff = top - bottom;
                float len = diff.magnitude;
                if (len > 0.01f)
                {
                    blackConnectingRodTransform.position = (bottom + top) * 0.5f;
                    blackConnectingRodTransform.rotation = Quaternion.FromToRotation(Vector3.up, diff / len);
                    blackConnectingRodTransform.localScale = new Vector3(0.036f, len * 0.5f, 0.036f);
                }
            }
        }

        private void UpdateLdrIndicator()
        {
            if (ldrIndicatorRenderer == null || _ldrMpb == null) return;
            Color ledCol = LdrBallDetected ? LauncherPalette.UiReadyGreen : LauncherPalette.UiTextDim;
            Color emCol = LdrBallDetected ? LauncherPalette.UiReadyGreen * 2.2f : Color.black;
            ldrIndicatorRenderer.GetPropertyBlock(_ldrMpb);
            _ldrMpb.SetColor(BaseColorId, ledCol);
            _ldrMpb.SetColor(EmissionColorId, emCol);
            ldrIndicatorRenderer.SetPropertyBlock(_ldrMpb);
        }
    }
}
