using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace LauncherSim
{
    public enum RobotOperationMode
    {
        Attack = 0,  // Balls loaded in hopper; lower motor drives 5-stage gear train -> eccentric top 40T rim -> stiff spring snap toward +Z
        Defense = 1  // Hopper empty; upper motor drives 36:24 gears -> constant-length rigid crank-rocker -> 4-bar parallelogram shield oscillation
    }

    /// <summary>
    /// v4 Exact Physical Kinematics & Dynamics for Team 14 Dual-Motor Attack & Defense Mechanism:
    ///   1. LOWER ATTACK 5-STAGE GEAR TRAIN (Exact user specification & 1.png):
    ///      - Brown 28T (motor +Z shaft) -> meshes with 8T gray pinion (-28/8)
    ///      - Coaxial Z-axis 1-start helical worm gear -> 90-deg mesh with HORIZONTAL 24T gray intermediate gear (CCW, 1/24)
    ///      - Horizontal 24T intermediate gear -> meshes with HORIZONTAL Bottom 40T gray gear (CW, 24/40 => exact 40:1 overall!)
    ///      - Bottom 40T center vertical axle pins directly to the OUTER EDGE of Top 40T eccentric gear (e = 0.145)
    ///      - Top 40T's ACTUAL outer toothed perimeter pushes the red striker arm's tip roller pin outward via exact
    ///        Euclidean circle-circle tangency until geometric drop-off (d_PE + R_contact < L_tip)!
    ///      - High-stiffness Hooke's Law rotational spring ODE (wn = 78 rad/s, ~3.45x stiffer k) whips striker forward,
    ///        physically impacting the chambered ping-pong ball from rest toward +Z with high energy!
    ///   2. UPPER DEFENSE RIGID CRANK-ROCKER:
    ///      - White 36T <-> Gray 24T (-24/36) -> coaxial spoked crank wheel -> exact constant-length (0.000 mm error)
    ///        black connecting rod -> black & blue 4-bar parallelogram keeping blue defense shield upright while oscillating.
    /// </summary>
    public class LauncherMechanism : MonoBehaviour
    {
        [Header("Prefabs & Audio/VFX")]
        [SerializeField] private GameObject ballPrefab;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private LauncherVfx vfxController;
        [SerializeField] private CinemachineImpulseSource fireImpulseSource;

        [Header("Lower Attack 5-Stage Gear Train (Worm -> 24T -> Bottom 40T + Edge-Pinned Eccentric Top 40T)")]
        [SerializeField] private Transform lowerBrownGearTransform;
        [SerializeField] private Transform wormPinionTransform;
        [SerializeField] private Transform wormGearTransform;
        [SerializeField] private Transform intermediateGear24Transform; // NEW: Horizontal 24T between worm & bottom 40T!
        [SerializeField] private Transform gear40BottomPivot;           // Fixed vertical axle driving edge-pinned eccentric top 40T!
        [SerializeField] private Transform redStrikerPivot;
        [SerializeField] private DynamicCoilSpring coilSpring;

        [Header("Upper Defense Drivetrain (Constant-Length Rigid Crank-Rocker -> 4-Bar Parallelogram)")]
        [SerializeField] private Transform upperWhiteCamTransform;
        [SerializeField] private Transform upperGrayGearTransform;
        [SerializeField] private Transform upperSpokedWheelTransform;
        [SerializeField] private Transform upperCrankPinTransform;
        [SerializeField] private Transform blackParallelogramPivot;
        [SerializeField] private Transform blueParallelogramPivot;
        [SerializeField] private Transform blueRockerPinTransform;
        [SerializeField] private Transform blackConnectingRodTransform;
        [SerializeField] private Transform defenseShieldAssembly;

        [Header("Hopper, Cradle, LDR & Launch Exit (+Z = Robot Forward)")]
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
        [SerializeField] private Vector2 gear40CenterXZ = new Vector2(0.00f, -0.363f); // Exact pitch mesh with 24T at (-0.135, -0.05)!
        [SerializeField] private float top40Eccentricity = 0.145f;     // Bottom 40T axle pinned right near edge of Top 40T (1.png!)
        [SerializeField] private float camRimContactRadius = 0.255f;   // Top 40T outer radius (0.225) + follower tip roller radius (0.030)
        [SerializeField] private float followerTipLength = 0.945f;     // Radial distance from striker pivot to downward tip roller pin
        [SerializeField] private float followerRestAngleDeg = 50.0f;   // Clockwise from +X in XZ at striker alpha = 0
        [SerializeField] private float maxStrikerDrawDeg = 24.0f;
        [SerializeField] private float camRevPerSecond = 0.68f;

        // Exact Rigid Crank-Rocker Geometry (XY plane at Z = +0.26)
        [SerializeField] private Vector2 crankCenterXY = new Vector2(-0.44f, 0.73f);
        [SerializeField] private float crankPinRadius = 0.072f;
        [SerializeField] private Vector2 bluePivotXY = new Vector2(-0.50f, 1.48f);
        [SerializeField] private float bluePinArmRadius = 0.190f;
        [SerializeField] private float parallelogramArmLength = 0.540f;
        [SerializeField] private float parallelogramNeutralDeg = -16.0f;

        // High-Stiffness Spring-Mass-Damper ODE & Powerful Launch Physics (k ~3.45x stiffer!)
        [SerializeField] private float springNaturalFreq = 78f;        // rad/s (high spring constant k!)
        [SerializeField] private float springDampingRatio = 0.26f;     // Snappy, energetic mechanical rebound
        [SerializeField] private float springPreloadEqDeg = -5.0f;     // Forward spring preload for peak speed at impact
        [SerializeField] private float baseLaunchSpeed = 18.5f;        // units/s at 1.0x k (strong high-k launch!)
        [SerializeField] private float launchElevationDeg = 9.0f;

        public event Action<PingPongBall> OnBallLaunched;
        public event Action OnMechanismStateChanged;

        // Public Telemetry
        public RobotOperationMode Mode => _mode;
        public float SpringStretch01 => Mathf.Clamp01(_strikerAlphaDeg / Mathf.Max(1f, maxStrikerDrawDeg));
        public float CamAngleDeg => Mathf.Repeat(_gear40CwDeg, 360f);
        public float Gear24AngleDeg => Mathf.Repeat(_gear24CcwDeg, 360f);
        public float UpperCrankAngleDeg => Mathf.Repeat(_upperCrankDeg, 360f);
        public float ShieldLiftCm => _currentShieldDy * 10f;
        public float RigidRodErrorMm => _lastRodErrorMm;
        public bool CamEngaged => _camRimEngaged;
        public int MagazineCount => _magazineBalls.Count;
        public int MaxMagazineCapacity => maxMagazineCapacity;
        public bool ChamberHasBall => _chamberBall != null && !_chamberBall.IsLaunched;
        public bool LdrBallDetected => ChamberHasBall;
        public bool LdrAutoFireEnabled => _ldrAutoFire;
        public bool ContinuousFireEnabled => _continuousFire;
        public bool DefenseOscillating => _defenseOscillating;
        public bool CutawayEnabled => _cutawayEnabled;
        public float LaunchPowerMultiplier => _launchPower; // Spring stiffness multiplier k (0.6x .. 1.6x)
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
        private float _gear40CwDeg;       // Cumulative CW rotation of Bottom 40T & Edge-Pinned Top 40T
        private float _gear24CcwDeg;      // Exact 40/24 CCW rotation of Intermediate 24T gear!
        private float _wormAngleDeg;      // Exact 40:1 helical worm rotation!
        private float _strikerAlphaDeg;   // Physical striker angle (+deg = drawn back toward -Z, 0 = impact plane)
        private float _strikerOmegaDeg;   // Angular velocity (deg/s)
        private bool _camRimEngaged;
        private bool _armedForImpact;
        private float _lastRatchetAlpha;
        private float _lowerMotorRpm;
        private float _launchPower = 1.0f;

        // Upper Defense Rigid Crank-Rocker State
        private bool _defenseOscillating;
        private float _manualUpperDir;
        private float _upperCrankDeg;
        private float _upperMotorRpm;
        private float _rigidRodLength;
        private float _currentShieldDy;
        private float _lastRodErrorMm;

        private bool _cutawayEnabled;

        private Quaternion _strikerBaseRot;
        private Vector3 _shieldBaseLocalPos;
        private bool _posesCached;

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
            Transform interGear24,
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
            intermediateGear24Transform = interGear24;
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
        public void SetLaunchPower(float mult) => _launchPower = Mathf.Clamp(mult, 0.6f, 1.6f);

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
            _gear24CcwDeg = 0f;
            _wormAngleDeg = 0f;
            _strikerAlphaDeg = 0f;
            _strikerOmegaDeg = 0f;
            _camRimEngaged = false;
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

        // -------------------- Real-Time Physics & Kinematics --------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                if (audioController != null) audioController.UpdateMotorLoops(0f, 0f, 0f);
                return;
            }

            // Fine physics sub-stepping for stiff high-k spring stability (wn = 78 rad/s -> subDt <= 2 ms!)
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.002f), 1, 12);
            float subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                StepAttackEccentricRimPhysics(subDt);
            }

            UpdateDefenseCrankRocker(dt);
            UpdateGravityBallFeed(dt);
            ApplyAllKinematics();
            UpdateLdrIndicator();

            if (audioController != null)
                audioController.UpdateMotorLoops(_lowerMotorRpm / 180f, _upperMotorRpm / 160f, Time.timeScale);
        }

        private void StepAttackEccentricRimPhysics(float dt)
        {
            _lowerMotorRpm = 0f;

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
                // Exact 5-stage gear ratios:
                //   Worm -> 24T intermediate (1:24, CCW) -> Bottom 40T (24:40, CW) => overall 40:1!
                _gear24CcwDeg = -_gear40CwDeg * (40f / 24f);
                _wormAngleDeg = _gear40CwDeg * 40f;
                _lowerMotorRpm = 175f * motorDrive;
            }

            float curMod = Mathf.Repeat(_gear40CwDeg, 360f);

            // Stop single-shot smoothly after completing one full revolution back to home
            if (_singleCycleActive && !_continuousFire && motorDrive > 0f && prevMod > 300f && curMod < 45f)
            {
                _singleCycleActive = false;
                _gear40CwDeg = Mathf.Floor(_gear40CwDeg / 360f) * 360f;
                _gear24CcwDeg = -_gear40CwDeg * (40f / 24f);
                _wormAngleDeg = _gear40CwDeg * 40f;
            }

            // --- EXACT EUCLIDEAN CIRCLE-TO-TIP-ROLLER TANGENCY SOLVER (1.png!) ---
            // Bottom 40T axle at gear40CenterXZ is fixed to the OUTER EDGE of Top 40T (eccentricity e = 0.145).
            // As Bottom 40T spins CW (+psi), Top 40T center E(psi) orbits CW around gear40CenterXZ:
            float psiRad = _gear40CwDeg * Mathf.Deg2Rad;
            Vector2 top40CenterXZ = new Vector2(
                gear40CenterXZ.x + top40Eccentricity * Mathf.Cos(psiRad),
                gear40CenterXZ.y - top40Eccentricity * Mathf.Sin(psiRad));

            Vector2 pe = top40CenterXZ - strikerPivotXZ;
            float dPE = pe.magnitude;
            // Exact circle-circle intersection between:
            //   Circle 1: Tip roller pin orbit around strikerPivotXZ with radius followerTipLength (L_tip = 0.945)
            //   Circle 2: Eccentric Top 40T outer rim around top40CenterXZ with radius camRimContactRadius (R_contact = 0.255)
            bool rimCanReachTip = (dPE + camRimContactRadius) >= followerTipLength && Mathf.Abs(dPE - camRimContactRadius) <= followerTipLength;
            float tangentAlphaDeg = -999f;

            if (rimCanReachTip)
            {
                float betaEDeg = Mathf.Atan2(-pe.y, pe.x) * Mathf.Rad2Deg; // CW from +X
                float cosGamma = Mathf.Clamp(
                    (dPE * dPE + followerTipLength * followerTipLength - camRimContactRadius * camRimContactRadius)
                    / Mathf.Max(0.0001f, 2f * dPE * followerTipLength),
                    -1f, 1f);
                float gammaDeg = Mathf.Acos(cosGamma) * Mathf.Rad2Deg;
                // Clockwise (-Z) tangent edge of the eccentric Top 40T disk pushes tip roller clockwise!
                float betaTipDeg = betaEDeg + gammaDeg;
                tangentAlphaDeg = betaTipDeg - followerRestAngleDeg;
            }

            bool activePushArc = rimCanReachTip && tangentAlphaDeg > 0.2f && tangentAlphaDeg <= maxStrikerDrawDeg + 2f;

            if (!_camRimEngaged)
            {
                if (activePushArc && Mathf.Abs(tangentAlphaDeg - _strikerAlphaDeg) < 7.0f)
                {
                    _camRimEngaged = true;
                    _armedForImpact = false;
                    _lastRatchetAlpha = _strikerAlphaDeg;
                }
            }

            if (_camRimEngaged)
            {
                if (activePushArc && tangentAlphaDeg >= _strikerAlphaDeg - 2.0f)
                {
                    float prevAlpha = _strikerAlphaDeg;
                    _strikerAlphaDeg = Mathf.Max(_strikerAlphaDeg, tangentAlphaDeg);
                    _strikerOmegaDeg = (_strikerAlphaDeg - prevAlpha) / Mathf.Max(0.0001f, dt);

                    if (_strikerAlphaDeg - _lastRatchetAlpha >= 5.0f)
                    {
                        _lastRatchetAlpha = _strikerAlphaDeg;
                        if (audioController != null) audioController.PlaySpringTick(SpringStretch01);
                    }
                }
                else
                {
                    // TRUE GEOMETRIC TANGENCY DROP-OFF! Eccentric Top 40T rim clears follower tip roller (dPE + R_contact < L_tip)!
                    _camRimEngaged = false;
                    if (_strikerAlphaDeg > 9f)
                    {
                        _armedForImpact = true;
                        _strikerOmegaDeg = 0f;
                        if (audioController != null)
                            audioController.PlayStrikerFire(Mathf.InverseLerp(0.6f, 1.6f, _launchPower));
                        if (fireImpulseSource != null)
                            fireImpulseSource.GenerateImpulse(new Vector3(0f, -0.045f, -0.085f) * _launchPower);
                    }
                }
            }
            else
            {
                // --- HIGH-STIFFNESS 2ND-ORDER HOOKE'S LAW SPRING-MASS-DAMPER ODE ---
                // Effective stiffness k scales with _launchPower -> wn = springNaturalFreq * sqrt(_launchPower)!
                float wn = springNaturalFreq * Mathf.Sqrt(_launchPower);
                float eqDeg = _armedForImpact ? springPreloadEqDeg : 0f;
                float prevAlpha = _strikerAlphaDeg;

                float accelDeg = -wn * wn * (_strikerAlphaDeg - eqDeg) - 2f * springDampingRatio * wn * _strikerOmegaDeg;
                _strikerOmegaDeg += accelDeg * dt;
                _strikerAlphaDeg += _strikerOmegaDeg * dt;

                if (_strikerAlphaDeg < -6.0f)
                {
                    _strikerAlphaDeg = -6.0f;
                    _strikerOmegaDeg = Mathf.Abs(_strikerOmegaDeg) * 0.22f;
                }

                // EXACT PADDLE-TO-BALL IMPACT!
                if (_armedForImpact && prevAlpha > 0f && _strikerAlphaDeg <= 0f)
                {
                    _armedForImpact = false;
                    if (ChamberHasBall)
                    {
                        float impactOmegaRad = Mathf.Abs(_strikerOmegaDeg) * Mathf.Deg2Rad;
                        ImpactLaunchChamberedBall(impactOmegaRad);
                    }
                }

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
            _chamberRefillDelay = 0.20f;

            Vector3 impactWorldPos = ball.transform.position;
            ball.transform.SetParent(null, worldPositionStays: true);

            Rigidbody rb = ball.Body;
            rb.isKinematic = false;
            rb.detectCollisions = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            float elevRad = launchElevationDeg * Mathf.Deg2Rad;
            float yawSpread = UnityEngine.Random.Range(-0.9f, 0.9f) * Mathf.Deg2Rad;
            Vector3 localDir = new Vector3(
                Mathf.Sin(yawSpread),
                Mathf.Sin(elevRad),
                Mathf.Cos(elevRad) * Mathf.Cos(yawSpread)).normalized;

            Vector3 worldDir = transform.TransformDirection(localDir);

            // Real physical velocity proportional to striker impact omega & sqrt(spring constant k)!
            float normalizedImpulse = Mathf.Clamp(strikerOmegaRad / 23.0f, 0.78f, 1.35f);
            float speed = baseLaunchSpeed * Mathf.Sqrt(_launchPower) * normalizedImpulse;

            rb.linearVelocity = worldDir * speed;
            rb.angularVelocity = transform.TransformDirection(new Vector3(-24f * Mathf.Sqrt(_launchPower), 0f, 0f));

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

            if (!ChamberHasBall && _chamberDroppingBall == null && _chamberRefillDelay <= 0f
                && _magazineBalls.Count > 0 && !_armedForImpact && _strikerAlphaDeg >= -1.5f)
            {
                StartGravityBallDrop(instant: false);
            }

            if (_chamberDroppingBall != null && chamberRestPoint != null)
            {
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
            // --- 1. LOWER ATTACK 5-STAGE GEAR TRAIN ---
            // Stage 1 -> 2: Brown 28T <-> Gray 8T Pinion (-8 / 28)
            if (lowerBrownGearTransform != null)
                lowerBrownGearTransform.localRotation = Quaternion.Euler(0f, 0f, -_wormAngleDeg * (8f / 28f));
            if (wormPinionTransform != null)
                wormPinionTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            // Stage 3: Coaxial Z-axis Helical Worm Gear
            if (wormGearTransform != null)
                wormGearTransform.localRotation = Quaternion.Euler(0f, 0f, _wormAngleDeg);
            // Stage 4: Horizontal 24T Intermediate Gear (CCW = -Y, 1/24 of worm)
            if (intermediateGear24Transform != null)
                intermediateGear24Transform.localRotation = Quaternion.Euler(0f, _gear24CcwDeg, 0f);
            // Stage 5: Horizontal Bottom 40T + Edge-Pinned Eccentric Top 40T (CW = +Y, 24/40 of 24T => 1/40 of worm!)
            if (gear40BottomPivot != null)
                gear40BottomPivot.localRotation = Quaternion.Euler(0f, _gear40CwDeg, 0f);

            if (redStrikerPivot != null)
                redStrikerPivot.localRotation = _strikerBaseRot * Quaternion.Euler(0f, _strikerAlphaDeg, 0f);

            if (coilSpring != null)
                coilSpring.RebuildNow();

            // --- 2. UPPER DEFENSE RIGID CRANK-ROCKER ---
            if (upperWhiteCamTransform != null)
                upperWhiteCamTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCrankDeg * (24f / 36f));
            if (upperGrayGearTransform != null)
                upperGrayGearTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCrankDeg);
            if (upperSpokedWheelTransform != null)
                upperSpokedWheelTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCrankDeg);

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

            float theta0Rad = parallelogramNeutralDeg * Mathf.Deg2Rad;
            float dx = parallelogramArmLength * (Mathf.Cos(thetaRad) - Mathf.Cos(theta0Rad));
            float dy = parallelogramArmLength * (Mathf.Sin(thetaRad) - Mathf.Sin(theta0Rad));
            _currentShieldDy = dy;

            if (defenseShieldAssembly != null)
                defenseShieldAssembly.localPosition = _shieldBaseLocalPos + new Vector3(dx, dy, 0f);

            if (blackConnectingRodTransform != null && upperCrankPinTransform != null && blueRockerPinTransform != null)
            {
                Vector3 bottom = upperCrankPinTransform.position;
                Vector3 top = blueRockerPinTransform.position;
                Vector3 diff = top - bottom;
                float len = diff.magnitude;
                _lastRodErrorMm = Mathf.Abs(len - _rigidRodLength) * 100f;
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
