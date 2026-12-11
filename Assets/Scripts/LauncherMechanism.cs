using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace LauncherSim
{
    public enum RobotOperationMode
    {
        Attack = 0,  // Balls loaded in blue hopper, lower motor drives 40:1 worm -> eccentric 40T cam -> spring snap toward +Z
        Defense = 1  // Hopper empty, upper motor drives 36:24 gears -> rigid crank-rocker -> 4-bar parallelogram shield oscillation
    }

    /// <summary>
    /// Physically faithful kinematics & dynamics for the Team 14 dual-motor LEGO Technic mechanism:
    ///   1. LOWER ATTACK DRIVETRAIN:
    ///      - Exact gear ratios: Brown 28T <-> Pinion 12T (-12/28), 1-start Z-axis Worm <-> Horizontal Bottom 40T (40:1 CW).
    ///      - True 2D geometric contact between the eccentric top 40T cam drive pin Q(psi) and the red striker catch peg
    ///        (no clipping, no fake cosine curve!): pin engages catch peg on the +X/-Z push arc, smoothly draws striker CW
    ///        stretching the steel coil spring, then physically slips off when |Q(psi) - P| drops below inner peg radius!
    ///      - Real 2nd-order rotational spring-mass-damper ODE snaps striker forward upon slip-off; ball launches directly
    ///        from its real chamber position at the exact instant the moving red paddle impacts the ball's -Z surface!
    ///   2. UPPER DEFENSE DRIVETRAIN:
    ///      - Exact gear ratio: White 36T <-> Gray 24T (-36/24) coaxial with spoked crank wheel.
    ///      - Exact analytical circle-circle rigid-rod crank-rocker solver: black connecting rod length L_rod stays 100%
    ///        constant across the entire 360-deg cycle (crank pin UP pushes parallelogram UP, crank pin DOWN pulls it DOWN!).
    ///   3. GRAVITY BALL FEED:
    ///      - True gravitational acceleration (y = y0 - 0.5*g*t^2) from hopper tube into lower launch cradle once striker clears.
    /// </summary>
    public class LauncherMechanism : MonoBehaviour
    {
        [Header("Prefabs & Audio/VFX")]
        [SerializeField] private GameObject ballPrefab;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private LauncherVfx vfxController;
        [SerializeField] private CinemachineImpulseSource fireImpulseSource;

        [Header("Lower Attack Drivetrain (Exact 40:1 Worm -> Eccentric 40T Cam -> Spring ODE)")]
        [SerializeField] private Transform lowerBrownGearTransform;
        [SerializeField] private Transform wormPinionTransform;
        [SerializeField] private Transform wormGearTransform;
        [SerializeField] private Transform gear40BottomPivot;
        [SerializeField] private Transform redStrikerPivot;
        [SerializeField] private DynamicCoilSpring coilSpring;

        [Header("Upper Defense Drivetrain (Exact Constant-Length Crank-Rocker -> 4-Bar Parallelogram)")]
        [SerializeField] private Transform upperWhiteCamTransform;
        [SerializeField] private Transform upperGrayGearTransform;
        [SerializeField] private Transform upperSpokedWheelTransform;
        [SerializeField] private Transform upperCrankPinTransform;
        [SerializeField] private Transform blackParallelogramPivot;
        [SerializeField] private Transform blueParallelogramPivot;
        [SerializeField] private Transform blueRockerPinTransform;
        [SerializeField] private Transform blackConnectingRodTransform;
        [SerializeField] private Transform defenseShieldAssembly;

        [Header("Hopper, Cradle, LDR & Launch Exit (+Z = Photo 1 Rear)")]
        [SerializeField] private Transform magazineStackOrigin;
        [SerializeField] private Transform chamberRestPoint;
        [SerializeField] private Transform muzzleExitPoint;
        [SerializeField] private Renderer ldrIndicatorRenderer;
        [SerializeField] private Renderer[] cutawayWallRenderers;
        [SerializeField] private Material opaqueBlueMaterial;
        [SerializeField] private Material xrayBlueMaterial;

        [Header("Exact Physical Geometry Constants (DualMotorLauncher Local Space, 1 unit = 10 cm)")]
        [SerializeField] private int maxMagazineCapacity = 4;
        [SerializeField] private Vector2 strikerPivotXZ = new Vector2(-0.36f, 0.16f);
        [SerializeField] private Vector2 gear40CenterXZ = new Vector2(-0.02f, -0.34f);
        [SerializeField] private float camDrivePinRadius = 0.240f;     // Drive pin radius from gear40Center on eccentric top 40T
        [SerializeField] private float followerRestAngleDeg = 53.5f;   // Clockwise from +X in XZ at striker alpha = 0
        [SerializeField] private float catchPegMinDist = 0.640f;       // Inner slip-off radius of catch peg from striker pivot
        [SerializeField] private float catchPegMaxDist = 0.865f;       // Outer tip radius of catch peg from striker pivot
        [SerializeField] private float pinContactOffsetRad = 0.042f;   // Half-thickness angular contact clearance (rad)
        [SerializeField] private float maxStrikerDrawDeg = 25.0f;      // Physical full-draw angle reference
        [SerializeField] private float camRevPerSecond = 0.68f;        // 40T gear rev/s during firing

        // Exact Rigid Crank-Rocker Geometry (XY plane at Z = +0.26)
        [SerializeField] private Vector2 crankCenterXY = new Vector2(-0.44f, 0.73f);
        [SerializeField] private float crankPinRadius = 0.072f;
        [SerializeField] private Vector2 bluePivotXY = new Vector2(-0.50f, 1.48f);
        [SerializeField] private float bluePinArmRadius = 0.190f;
        [SerializeField] private float parallelogramArmLength = 0.540f;
        [SerializeField] private float parallelogramNeutralDeg = -16.0f;

        // Spring-Mass-Damper & Launch Physics
        [SerializeField] private float springNaturalFreq = 42f;        // rad/s (snappy real steel extension spring!)
        [SerializeField] private float springDampingRatio = 0.36f;     // Crisp physical rebound settle
        [SerializeField] private float springPreloadEqDeg = -4.5f;     // Slight forward preload so paddle hits ball at peak speed!
        [SerializeField] private float baseLaunchSpeed = 12.2f;        // units/s at 1.0x tension (1.22 m/s scaled)
        [SerializeField] private float launchElevationDeg = 8.5f;

        public event Action<PingPongBall> OnBallLaunched;
        public event Action OnMechanismStateChanged;

        // Public Telemetry
        public RobotOperationMode Mode => _mode;
        public float SpringStretch01 => Mathf.Clamp01(_strikerAlphaDeg / Mathf.Max(1f, maxStrikerDrawDeg));
        public float CamAngleDeg => Mathf.Repeat(_gear40CwDeg, 360f);
        public float UpperCrankAngleDeg => Mathf.Repeat(_upperCrankDeg, 360f);
        public float ShieldLiftCm => _currentShieldDy * 10f;
        public float RigidRodErrorMm => _lastRodErrorMm;
        public bool CamEngaged => _camPinEngaged;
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
        public float StrikerAlphaDeg => _strikerAlphaDeg;

        private RobotOperationMode _mode = RobotOperationMode.Attack;

        // Lower Attack Physics State
        private bool _singleCycleActive;
        private bool _continuousFire;
        private bool _ldrAutoFire;
        private float _ldrHoldTimer;
        private float _manualLowerDir;
        private float _gear40CwDeg;       // Cumulative CW rotation of bottom 40T gear (deg)
        private float _wormAngleDeg;      // Exact 40:1 worm rotation (deg)
        private float _strikerAlphaDeg;   // Real physical striker angle (+deg = drawn back toward -Z, 0 = impact plane, -deg = follow-through)
        private float _strikerOmegaDeg;   // Angular velocity (deg/s)
        private bool _camPinEngaged;
        private bool _armedForImpact;     // True right after cam slip-off until paddle strikes ball at alpha <= 0
        private float _lastRatchetAlpha;
        private float _lowerMotorRpm;
        private float _launchPower = 1.0f;

        // Upper Defense Rigid Crank-Rocker State
        private bool _defenseOscillating;
        private float _manualUpperDir;
        private float _upperCrankDeg;
        private float _upperMotorRpm;
        private float _rigidRodLength;    // Exact constant distance between crank pin and blue arm pin!
        private float _currentShieldDy;
        private float _lastRodErrorMm;

        private bool _cutawayEnabled;

        // Base poses cached once from scene build
        private Quaternion _strikerBaseRot;
        private Vector3 _shieldBaseLocalPos;
        private bool _posesCached;

        // Gravity-fed Ping-Pong Balls (Attack mode only)
        private readonly List<GameObject> _magazineBalls = new List<GameObject>();
        private PingPongBall _chamberBall;
        private Transform _chamberDroppingBall;
        private float _dropVelocityY;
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
            ComputeConstantRigidRodLength();
        }

        private void Start()
        {
            CacheBasePoses();
            ComputeConstantRigidRodLength();
            SetOperationMode(RobotOperationMode.Attack, silent: true);
        }

        private void CacheBasePoses()
        {
            if (_posesCached) return;
            _posesCached = true;
            if (redStrikerPivot != null) _strikerBaseRot = redStrikerPivot.localRotation;
            if (defenseShieldAssembly != null) _shieldBaseLocalPos = defenseShieldAssembly.localPosition;
        }

        private void ComputeConstantRigidRodLength()
        {
            // Neutral crank pin at phi = 0 deg, neutral blue arm at parallelogramNeutralDeg (-16 deg)
            Vector2 pCrank0 = crankCenterXY + new Vector2(crankPinRadius, 0f);
            float th0 = parallelogramNeutralDeg * Mathf.Deg2Rad;
            Vector2 pBlue0 = bluePivotXY + new Vector2(Mathf.Cos(th0) * bluePinArmRadius, Mathf.Sin(th0) * bluePinArmRadius);
            _rigidRodLength = Vector2.Distance(pCrank0, pBlue0);
        }

        // -------------------- Mode & Public Controls --------------------

        public void SetOperationMode(RobotOperationMode mode, bool silent = false)
        {
            _mode = mode;

            if (_mode == RobotOperationMode.Attack)
            {
                _defenseOscillating = false;
                _manualUpperDir = 0f;
                _upperCrankDeg = 0f;

                RefillMagazine(silent: true);
                if (!ChamberHasBall && _chamberDroppingBall == null)
                    StartGravityBallDrop(instant: true);
            }
            else
            {
                // Defense mode: Attack & Defense are separate — hopper is EMPTY while blue shield oscillates!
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
                StartGravityBallDrop(instant: false);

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
                SetOperationMode(RobotOperationMode.Defense, silent: true);
            else
                _defenseOscillating = enabled;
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
            // Max 4 total: 1 in chamber + 3 stacked cleanly inside blue hopper (or 4 if chamber empty)
            int targetHopper = ChamberHasBall ? Mathf.Max(0, maxMagazineCapacity - 1) : maxMagazineCapacity;
            while (_magazineBalls.Count < targetHopper)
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
                ball.transform.localPosition = new Vector3(0f, idx * 0.402f + 0.14f, 0f);
                _magazineBalls.Add(ball);
                added++;
            }

            if (!ChamberHasBall && _chamberDroppingBall == null)
                StartGravityBallDrop(instant: silent);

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
            _strikerAlphaDeg = 0f;
            _strikerOmegaDeg = 0f;
            _camPinEngaged = false;
            _armedForImpact = false;
            _upperCrankDeg = 0f;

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

        // -------------------- Real-Time Rigid-Body Kinematics & Physics --------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                if (audioController != null) audioController.UpdateMotorLoops(0f, 0f, 0f);
                return;
            }

            // Sub-step spring-cam dynamics for rock-solid physical accuracy even at 1x speed!
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.004f), 1, 8);
            float subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                StepAttackEccentricCamPhysics(subDt);
            }

            UpdateDefenseCrankRocker(dt);
            UpdateGravityBallFeed(dt);
            ApplyAllKinematics();
            UpdateLdrIndicator();

            if (audioController != null)
                audioController.UpdateMotorLoops(_lowerMotorRpm / 180f, _upperMotorRpm / 160f, Time.timeScale);
        }

        private void StepAttackEccentricCamPhysics(float dt)
        {
            _lowerMotorRpm = 0f;

            // Optional LDR GPIO-34 auto-fire (same logic as mecanum.ino!)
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
                motorDrive = _manualLowerDir;
            else if (_continuousFire || _singleCycleActive)
                motorDrive = 1f;

            float prevMod = Mathf.Repeat(_gear40CwDeg, 360f);

            if (Mathf.Abs(motorDrive) > 0.01f)
            {
                float dCamDeg = motorDrive * (camRevPerSecond * 360f) * dt;
                _gear40CwDeg += dCamDeg;
                // Exact 40:1 helical worm gear ratio!
                _wormAngleDeg = _gear40CwDeg * 40f;
                _lowerMotorRpm = 175f * motorDrive;
            }

            float curMod = Mathf.Repeat(_gear40CwDeg, 360f);

            // Stop single-shot smoothly after completing one full revolution back past slip-off to neutral
            if (_singleCycleActive && !_continuousFire && motorDrive > 0f && prevMod > 300f && curMod < 45f)
            {
                _singleCycleActive = false;
                _gear40CwDeg = Mathf.Floor(_gear40CwDeg / 360f) * 360f;
                _wormAngleDeg = _gear40CwDeg * 40f;
                curMod = 0f;
            }

            // --- EXACT 2D GEOMETRIC CAM DRIVE-PIN TO CATCH-PEG CONTACT SOLVER (XZ Plane) ---
            float psiRad = _gear40CwDeg * Mathf.Deg2Rad;
            // Drive pin mounted on eccentric top 40T orbits CW (+Y in Unity left-handed XZ: x = +cos, z = -sin!)
            Vector2 pinXZ = new Vector2(
                gear40CenterXZ.x + camDrivePinRadius * Mathf.Cos(psiRad),
                gear40CenterXZ.y - camDrivePinRadius * Mathf.Sin(psiRad));

            Vector2 rel = pinXZ - strikerPivotXZ;
            float pinDist = rel.magnitude;
            // Clockwise angle from +X in XZ plane (matches Unity +Y rotation!)
            float pinAngleDeg = Mathf.Atan2(-rel.y, rel.x) * Mathf.Rad2Deg;
            float contactReqAlphaDeg = (pinAngleDeg + pinContactOffsetRad * Mathf.Rad2Deg) - followerRestAngleDeg;

            // Physical engagement condition:
            // Drive pin lies within the downward catch peg's radial span [catchPegMinDist, catchPegMaxDist]
            // AND is pressing against the catch peg from the +X push side (contactReqAlphaDeg > 0)!
            bool pinInsidePegBand = pinDist >= catchPegMinDist && pinDist <= catchPegMaxDist;
            bool pinPushingCatchPeg = pinInsidePegBand && contactReqAlphaDeg > 0.2f && contactReqAlphaDeg <= maxStrikerDrawDeg + 3f;

            // Prevent sudden re-grab on the return pass if striker is far ahead of pin
            if (!_camPinEngaged)
            {
                if (pinPushingCatchPeg && Mathf.Abs(contactReqAlphaDeg - _strikerAlphaDeg) < 6.5f)
                {
                    _camPinEngaged = true;
                    _armedForImpact = false;
                    _lastRatchetAlpha = _strikerAlphaDeg;
                }
            }

            if (_camPinEngaged)
            {
                if (pinPushingCatchPeg && contactReqAlphaDeg >= _strikerAlphaDeg - 1.5f)
                {
                    // Exact rigid tangent contact: red catch peg rides directly on the eccentric drive pin!
                    float prevAlpha = _strikerAlphaDeg;
                    _strikerAlphaDeg = Mathf.Max(_strikerAlphaDeg, contactReqAlphaDeg);
                    _strikerOmegaDeg = (_strikerAlphaDeg - prevAlpha) / Mathf.Max(0.0001f, dt);

                    if (_strikerAlphaDeg - _lastRatchetAlpha >= 5.5f)
                    {
                        _lastRatchetAlpha = _strikerAlphaDeg;
                        if (audioController != null) audioController.PlaySpringTick(SpringStretch01);
                    }
                }
                else
                {
                    // TRUE GEOMETRIC SLIP-OFF! Pin cleared the inner edge of the catch peg (pinDist < catchPegMinDist)!
                    _camPinEngaged = false;
                    if (_strikerAlphaDeg > 10f)
                    {
                        _armedForImpact = true;
                        _strikerOmegaDeg = 0f;
                        if (audioController != null)
                            audioController.PlayStrikerFire(Mathf.InverseLerp(0.6f, 1.4f, _launchPower));
                        if (fireImpulseSource != null)
                            fireImpulseSource.GenerateImpulse(new Vector3(0f, -0.035f, -0.06f) * _launchPower);
                    }
                }
            }
            else
            {
                // --- REAL 2ND-ORDER HOOKE'S LAW SPRING-MASS-DAMPER ODE ---
                // Steel extension spring pulls striker arm violently counter-clockwise (toward +Z launch exit)!
                float wn = springNaturalFreq * Mathf.Lerp(0.82f, 1.18f, Mathf.InverseLerp(0.6f, 1.4f, _launchPower));
                float eqDeg = _armedForImpact ? springPreloadEqDeg : 0f;
                float prevAlpha = _strikerAlphaDeg;

                float accelDeg = -wn * wn * (_strikerAlphaDeg - eqDeg) - 2f * springDampingRatio * wn * _strikerOmegaDeg;
                _strikerOmegaDeg += accelDeg * dt;
                _strikerAlphaDeg += _strikerOmegaDeg * dt;

                // Physical forward stop bumper on baseplate limits follow-through cleanly at -5.5 deg
                if (_strikerAlphaDeg < -5.5f)
                {
                    _strikerAlphaDeg = -5.5f;
                    _strikerOmegaDeg = Mathf.Abs(_strikerOmegaDeg) * 0.25f;
                }

                // EXACT PADDLE-TO-BALL IMPACT CHECK!
                // Ball rests with its -Z surface at alpha = 0 deg. The exact millisecond the forward-snapping
                // striker paddle crosses alpha <= 0 deg, it transfers real impact momentum to the chambered ball!
                if (_armedForImpact && prevAlpha > 0f && _strikerAlphaDeg <= 0f)
                {
                    _armedForImpact = false;
                    if (ChamberHasBall)
                    {
                        float impactOmegaRad = Mathf.Abs(_strikerOmegaDeg) * Mathf.Deg2Rad;
                        ImpactLaunchChamberedBall(impactOmegaRad);
                    }
                }

                // Settle quietly to 0 deg once kinetic energy dissipates
                if (!_armedForImpact && Mathf.Abs(_strikerAlphaDeg) < 0.08f && Mathf.Abs(_strikerOmegaDeg) < 2f)
                {
                    _strikerAlphaDeg = 0f;
                    _strikerOmegaDeg = 0f;
                }
            }
        }

        private void ImpactLaunchChamberedBall(float strikerOmegaRad)
        {
            if (_chamberBall == null || _chamberBall.IsLaunched) return;

            PingPongBall ball = _chamberBall;
            _chamberBall = null;
            _chamberRefillDelay = 0.22f; // Wait until striker rebounds clear before next ball drops in!

            // Detach cleanly AT ITS REAL CHAMBER POSITION (zero teleportation!)
            Vector3 impactWorldPos = ball.transform.position;
            ball.transform.SetParent(null, worldPositionStays: true);

            Rigidbody rb = ball.Body;
            rb.isKinematic = false;
            rb.detectCollisions = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            // Launch direction: straight along robot local +Z ("20261211_152453.jpg 的後方" = Robot Forward!)
            float elevRad = launchElevationDeg * Mathf.Deg2Rad;
            float yawSpread = UnityEngine.Random.Range(-1.1f, 1.1f) * Mathf.Deg2Rad;
            Vector3 localDir = new Vector3(
                Mathf.Sin(yawSpread),
                Mathf.Sin(elevRad),
                Mathf.Cos(elevRad) * Mathf.Cos(yawSpread)).normalized;

            Vector3 worldDir = transform.TransformDirection(localDir);

            // Real physical velocity proportional to striker angular speed * lever radius (1.32 units) & restitution!
            float normalizedImpulse = Mathf.Clamp(strikerOmegaRad / 12.5f, 0.72f, 1.35f);
            float speed = baseLaunchSpeed * _launchPower * normalizedImpulse;

            rb.linearVelocity = worldDir * speed;
            rb.angularVelocity = transform.TransformDirection(new Vector3(-18f * _launchPower, 0f, 0f));

            if (vfxController != null)
                vfxController.EmitMuzzleSnap(impactWorldPos + transform.forward * 0.16f, transform.forward);

            ball.Initialize(audioController, vfxController);
            ball.MarkLaunched(impactWorldPos, transform.forward);
            OnBallLaunched?.Invoke(ball);
            OnMechanismStateChanged?.Invoke();
        }

        private void UpdateDefenseCrankRocker(float dt)
        {
            _upperMotorRpm = 0f;

            float upperDrive = 0f;
            if (Mathf.Abs(_manualUpperDir) > 0.01f)
                upperDrive = _manualUpperDir;
            else if (_defenseOscillating)
                upperDrive = 1f;

            if (Mathf.Abs(upperDrive) > 0.01f)
            {
                _upperCrankDeg += upperDrive * 440f * dt;
                _upperMotorRpm = 146f * upperDrive;
            }
            else if (_mode == RobotOperationMode.Attack)
            {
                // Return crank smoothly to 0 deg so hopper rests aligned over cradle
                float mod = Mathf.Repeat(_upperCrankDeg, 360f);
                if (mod > 180f) mod -= 360f;
                if (Mathf.Abs(mod) > 0.4f)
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

            // Drop next ball by real gravity once chamber is empty and striker is settled near rest
            if (!ChamberHasBall && _chamberDroppingBall == null && _chamberRefillDelay <= 0f
                && _magazineBalls.Count > 0 && !_armedForImpact && _strikerAlphaDeg >= -1.5f)
            {
                StartGravityBallDrop(instant: false);
            }

            if (_chamberDroppingBall != null && chamberRestPoint != null)
            {
                // Real gravitational acceleration (y = y0 - 0.5 * g * t^2 at 10x scale, g = 45 units/s^2)
                _dropVelocityY -= 45f * dt;
                Vector3 pos = _chamberDroppingBall.localPosition;
                Vector3 target = chamberRestPoint.localPosition;
                pos.x = Mathf.MoveTowards(pos.x, target.x, dt * 4f);
                pos.z = Mathf.MoveTowards(pos.z, target.z, dt * 4f);
                pos.y += _dropVelocityY * dt;

                if (pos.y <= target.y)
                {
                    pos = target;
                    _chamberDroppingBall.SetParent(chamberRestPoint, false);
                    _chamberDroppingBall.localPosition = Vector3.zero;
                    _chamberDroppingBall = null;
                    _dropVelocityY = 0f;
                    if (audioController != null) audioController.PlayFeedDrop();
                    OnMechanismStateChanged?.Invoke();
                }
                else
                {
                    _chamberDroppingBall.localPosition = pos;
                }
            }

            // Stack balls remaining inside vertical blue hopper settle smoothly under gravity
            for (int i = 0; i < _magazineBalls.Count; i++)
            {
                GameObject b = _magazineBalls[i];
                if (b == null) continue;
                Vector3 target = new Vector3(0f, i * 0.402f + 0.14f, 0f);
                b.transform.localPosition = Vector3.MoveTowards(b.transform.localPosition, target, dt * 5.2f);
            }
        }

        private void StartGravityBallDrop(bool instant)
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
                _dropVelocityY = -0.4f;
            }
        }

        private void ApplyAllKinematics()
        {
            // --- 1. LOWER ATTACK DRIVETRAIN (Exact Gear Ratios & Real Cam-Striker Contact) ---
            // Brown 28T <-> Worm Pinion 12T: exact opposite spin ratio (-12 / 28)
            if (lowerBrownGearTransform != null)
                lowerBrownGearTransform.localRotation = Quaternion.Euler(0f, 0f, -_wormAngleDeg * (12f / 28f));
            if (wormPinionTransform != null)
                wormPinionTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            // Z-axis helical worm turns 40x per 1 CW revolution of horizontal bottom 40T gear!
            if (wormGearTransform != null)
                wormGearTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            if (gear40BottomPivot != null)
                gear40BottomPivot.localRotation = Quaternion.Euler(0f, _gear40CwDeg, 0f);

            // Real physical striker angle from cam-pin contact / spring ODE!
            if (redStrikerPivot != null)
                redStrikerPivot.localRotation = _strikerBaseRot * Quaternion.Euler(0f, _strikerAlphaDeg, 0f);

            if (coilSpring != null)
                coilSpring.RebuildNow();

            // --- 2. UPPER DEFENSE DRIVETRAIN (Exact 36:24 Gears + Constant-Length Rigid Crank-Rocker!) ---
            // Spoked crank wheel rotates around local +Z by _upperCrankDeg so pin Y = +r * sin(_upperCrankDeg)!
            // Meshing white 36T rotates opposite by exact tooth ratio (-24 / 36)!
            if (upperWhiteCamTransform != null)
                upperWhiteCamTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCrankDeg * (24f / 36f));
            if (upperGrayGearTransform != null)
                upperGrayGearTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCrankDeg);
            if (upperSpokedWheelTransform != null)
                upperSpokedWheelTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCrankDeg);

            // EXACT Analytical Circle-Circle Intersection for Rigid Rod Length L_rod!
            float phiRad = _upperCrankDeg * Mathf.Deg2Rad;
            Vector2 pCrank = crankCenterXY + new Vector2(Mathf.Cos(phiRad) * crankPinRadius, Mathf.Sin(phiRad) * crankPinRadius);
            Vector2 dVec = pCrank - bluePivotXY;
            float dist = dVec.magnitude;
            float cosAlpha = Mathf.Clamp((dist * dist + bluePinArmRadius * bluePinArmRadius - _rigidRodLength * _rigidRodLength)
                                         / Mathf.Max(0.0001f, 2f * dist * bluePinArmRadius), -1f, 1f);
            float thetaRad = Mathf.Atan2(dVec.y, dVec.x) + Mathf.Acos(cosAlpha);
            float thetaDeg = thetaRad * Mathf.Rad2Deg;

            if (blackParallelogramPivot != null)
                blackParallelogramPivot.localRotation = Quaternion.Euler(0f, 0f, thetaDeg);
            if (blueParallelogramPivot != null)
                blueParallelogramPivot.localRotation = Quaternion.Euler(0f, 0f, thetaDeg);

            // Exact 4-bar parallelogram upright coupler translation:
            // Both arm end pins remain 100.000% locked inside the blue shield mounting holes!
            float theta0Rad = parallelogramNeutralDeg * Mathf.Deg2Rad;
            float dx = parallelogramArmLength * (Mathf.Cos(thetaRad) - Mathf.Cos(theta0Rad));
            float dy = parallelogramArmLength * (Mathf.Sin(thetaRad) - Mathf.Sin(theta0Rad));
            _currentShieldDy = dy;

            if (defenseShieldAssembly != null)
                defenseShieldAssembly.localPosition = _shieldBaseLocalPos + new Vector3(dx, dy, 0f);

            // Position rigid black connecting rod cleanly between exact crank pin <-> blue rocker pin (CONSTANT length!)
            if (blackConnectingRodTransform != null && upperCrankPinTransform != null && blueRockerPinTransform != null)
            {
                Vector3 bottom = upperCrankPinTransform.position;
                Vector3 top = blueRockerPinTransform.position;
                Vector3 diff = top - bottom;
                float len = diff.magnitude;
                _lastRodErrorMm = Mathf.Abs(len - _rigidRodLength) * 100f; // 1 unit = 100 mm
                if (len > 0.01f)
                {
                    blackConnectingRodTransform.position = (bottom + top) * 0.5f;
                    blackConnectingRodTransform.rotation = Quaternion.FromToRotation(Vector3.up, diff / len);
                    blackConnectingRodTransform.localScale = new Vector3(0.036f, _rigidRodLength * 0.5f, 0.036f);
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
