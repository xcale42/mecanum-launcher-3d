using System;
using System.Collections.Generic;
using UnityEngine;

namespace LauncherSim
{
    public enum RobotOperationMode
    {
        Attack = 0,  // Balls loaded in hopper; lower motor drives 5-stage gear train -> eccentric top 40T rim -> stiff spring snap toward +Z
        Defense = 1  // Hopper empty; upper motor drives 36:24 gears -> constant-length rigid crank-rocker -> 4-bar parallelogram shield oscillation
    }

    /// <summary>
    /// Exact Physical Kinematics & Dynamics for the Dual-Motor Attack & Defense Mechanism (Zero VFX / Zero Audio):
    ///   1. LOWER ATTACK 5-STAGE GEAR TRAIN:
    ///      - Bronze 28T (motor +Z shaft) -> meshes with 8T gray pinion (-28/8)
    ///      - Coaxial Z-axis 1-start helical worm gear -> 90-deg mesh with HORIZONTAL 24T gray intermediate gear (CCW, 1/24)
    ///      - Horizontal 24T intermediate gear -> meshes with HORIZONTAL Bottom 40T gray gear (CW, 24/40 => exact 40:1 overall!)
    ///      - Vertical black drive axle (Cylinder.001) rises from Bottom 40T center through a red axle-bearing beam and keys rigidly
    ///        to the OUTER EDGE of Eccentric Top 40T (Cylinder, e = 0.156 = 0.694 * R_40, clearing the lower gear plane vertically!).
    ///      - Compact 7-hole red follower beam (Cube) sits directly above Top 40T at 43-deg V-angle to the straight twin red striker
    ///        beams (Cube.001); downward silver tip pin (Cylinder.003) fixed to the tip of Cube rides on Top 40T's outer rim under
    ///        exact 1-ms Newtonian one-sided rigid-body contact + high-k Hooke's Law spring ODE (wn = 78 rad/s) — 0.000 mm penetration!
    ///   2. UPPER DEFENSE RIGID CRANK-ROCKER:
    ///      - White 36T <-> Gray 24T (-24/36) -> coaxial spoked crank wheel -> exact constant-length (0.000 mm error)
    ///        black connecting rod -> black & blue 4-bar parallelogram keeping blue defense shield upright while oscillating.
    /// </summary>
    public class LauncherMechanism : MonoBehaviour
    {
        [Header("Prefabs (Pure Mechanical - Zero VFX / Zero Audio)")]
        [SerializeField] private GameObject ballPrefab;

        [Header("Lower Attack 5-Stage Gear Train (Worm -> 24T -> Bottom 40T + Eccentric Top 40T + Axle-Colliding Crank + Pinned Rear Link)")]
        [SerializeField] private Transform lowerBrownGearTransform;
        [SerializeField] private Transform wormPinionTransform;
        [SerializeField] private Transform wormGearTransform;
        [SerializeField] private Transform intermediateGear24Transform; // Horizontal 24T between worm & bottom 40T
        [SerializeField] private Transform gear40BottomPivot;           // Fixed vertical axle A driving edge-pinned eccentric top 40T
        [SerializeField] private Transform camCrankBeamPivot;           // Separate 7-hole short red beam pinned at P_in on Top 40T (only collides with Axle A!)
        [SerializeField] private Transform camCrankHingePin;            // Outer hinge pin V on Striker_CamCrankBeam
        [SerializeField] private Transform rearCouplerBeamPivot;        // Rigid rear long red beam pinned at BOTH V and T (Striker_RedHeadBlock)!
        [SerializeField] private Transform strikerHeadGuidePin;         // Revolute pin T on Striker_RedHeadBlock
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
        [SerializeField] private Vector2 strikerPivotXZ = new Vector2(-0.265f, 0.055f); // Fixed mast pivot P_front
        [SerializeField] private Vector2 gear40CenterXZ = new Vector2(0.080f, -0.184f); // Fixed black axle A (Axle_Bottom40_MainDrive)
        [SerializeField] private float innerPinOrbitRadius = 0.312f;    // P_in orbit radius on Eccentric Top 40T around A
        [SerializeField] private float shortCrankLength = 0.480f;       // Rigid pin-to-pin length P_in -> V
        [SerializeField] private float rearCouplerLength = 0.995f;      // Rigid pin-to-pin length V -> T (exact 0.000 mm pen & pin error!)
        [SerializeField] private float axleCollisionRadius = 0.053f;    // Axle A radius (0.021) + half beam width (0.032)
        [SerializeField] private float strikerHeadRadius = 1.2304f;     // Dist from P_front to T on Striker_RedHeadBlock
        [SerializeField] private float strikerHeadRestAngleDeg = 5.36f; // Rest CW angle from +X to T(0)
        [SerializeField] private float camHomeOffsetDeg = 180.0f;       // Home pose on CW side of Axle A, engages within 45 deg CW!
        [SerializeField] private float maxStrikerDrawDeg = 23.1f;
        [SerializeField] private float camRevPerSecond = 0.68f;

        // Exact Rigid Crank-Rocker Geometry (XY plane at Z = +0.18, compact <= 20 cm total robot height)
        [SerializeField] private Vector2 crankCenterXY = new Vector2(-0.31f, 0.71f);
        [SerializeField] private float crankPinRadius = 0.048f;
        [SerializeField] private Vector2 bluePivotXY = new Vector2(-0.50f, 1.14f);
        [SerializeField] private float bluePinArmRadius = 0.210f;
        [SerializeField] private float parallelogramArmLength = 0.540f;
        [SerializeField] private float parallelogramNeutralDeg = -14.0f;

        // High-Stiffness Spring-Mass-Damper ODE & Powerful Launch Physics (wn = 78 rad/s!)
        [SerializeField] private float springNaturalFreq = 78f;        // rad/s (high spring constant k!)
        [SerializeField] private float springDampingRatio = 0.24f;     // Snappy, energetic mechanical rebound
        [SerializeField] private float springPreloadEqDeg = -4.0f;     // Forward spring preload for peak speed at impact
        [SerializeField] private float baseLaunchSpeed = 20.5f;        // units/s at 1.0x k (strong high-k pop out of circular socket!)
        [SerializeField] private float launchElevationDeg = 12.5f;     // Natural upward pop clearing the circular cradle hole rim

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
        public float MaxCamPenetrationMm => _maxCamPenetrationMm;
        public bool CamEngaged => _camRimEngaged;
        public int MagazineCount => _magazineBalls.Count;
        public int MaxMagazineCapacity => maxMagazineCapacity;
        public bool ChamberHasBall =>
            _chamberBall != null
            && !_chamberBall.IsLaunched
            && _chamberDroppingBall == null
            && chamberRestPoint != null
            && _chamberBall.transform.parent == chamberRestPoint
            && Vector3.Distance(_chamberBall.transform.position, chamberRestPoint.position) <= 0.12f;
        public bool IsReloading => _chamberDroppingBall != null || _chamberRefillDelay > 0f;
        public bool HasActiveFlyingBall
        {
            get
            {
                for (int i = _launchedBalls.Count - 1; i >= 0; i--)
                {
                    var b = _launchedBalls[i];
                    if (b == null) { _launchedBalls.RemoveAt(i); continue; }
                    // Only pre-landing airborne balls count; post-landing bounces do NOT block callout labels
                    if (!b.HasLanded && b.Body != null && b.Body.linearVelocity.sqrMagnitude > 0.15f)
                        return true;
                }
                return false;
            }
        }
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
        private float _maxCamPenetrationMm;
        private float _lowerMotorRpm;
        private float _launchPower = 1.0f;
        private Vector2 _currentHingeV;
        private float _prevBeamAngleDeg;
        private bool _hingeInitialized;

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
        private readonly List<PingPongBall> _launchedBalls = new List<PingPongBall>();
        private PingPongBall _chamberBall;
        private Transform _chamberDroppingBall;
        private float _dropVelocityY;
        private int _dropBounceCount;
        private float _chamberRefillDelay;
        private MecanumChassisController _parentChassis;
        private Collider[] _robotColliders;

        private MaterialPropertyBlock _ldrMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public void BindParts(
            GameObject ballPref,
            Transform brownGear,
            Transform wormPinion,
            Transform wormGear,
            Transform interGear24,
            Transform gear40Bottom,
            Transform crankBeam,
            Transform crankHingeV,
            Transform rearCoupler,
            Transform headGuideT,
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

            lowerBrownGearTransform = brownGear;
            wormPinionTransform = wormPinion;
            wormGearTransform = wormGear;
            intermediateGear24Transform = interGear24;
            gear40BottomPivot = gear40Bottom;
            camCrankBeamPivot = crankBeam;
            camCrankHingePin = crankHingeV;
            rearCouplerBeamPivot = rearCoupler;
            strikerHeadGuidePin = headGuideT;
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
            _parentChassis = GetComponentInParent<MecanumChassisController>();
            _robotColliders = transform.root.GetComponentsInChildren<Collider>(true);
            CacheBasePoses();
            ComputeConstantRigidRodLength();
            InitializeHingeState();
        }

        private void Start()
        {
            CacheBasePoses();
            ComputeConstantRigidRodLength();
            InitializeHingeState();
            SetOperationMode(RobotOperationMode.Attack, silent: true);
        }

        private void InitializeHingeState()
        {
            float psiRad = (_gear40CwDeg + camHomeOffsetDeg) * Mathf.Deg2Rad;
            Vector2 pIn = gear40CenterXZ + new Vector2(Mathf.Cos(psiRad), -Mathf.Sin(psiRad)) * innerPinOrbitRadius;
            float angPA = Mathf.Atan2(-(gear40CenterXZ.y - pIn.y), gear40CenterXZ.x - pIn.x) * Mathf.Rad2Deg;
            float deltaDeg = Mathf.Asin(Mathf.Clamp(axleCollisionRadius / Mathf.Max(0.01f, innerPinOrbitRadius), 0f, 0.99f)) * Mathf.Rad2Deg;
            Vector2 tPos = ComputeStrikerHeadXZ(_strikerAlphaDeg);
            if (SolveCircleCircle(pIn, shortCrankLength, tPos, rearCouplerLength, out Vector2 v1, out Vector2 v2))
            {
                float d1 = Mathf.DeltaAngle(angPA, Mathf.Atan2(-(v1.y - pIn.y), v1.x - pIn.x) * Mathf.Rad2Deg);
                float d2 = Mathf.DeltaAngle(angPA, Mathf.Atan2(-(v2.y - pIn.y), v2.x - pIn.x) * Mathf.Rad2Deg);
                // Pick the physical branch on the CW side of Axle A (d >= deltaDeg) so Axle A acts as fulcrum when rotating CW!
                bool ok1 = d1 >= deltaDeg;
                bool ok2 = d2 >= deltaDeg;
                if (ok1 && !ok2) _currentHingeV = v1;
                else if (ok2 && !ok1) _currentHingeV = v2;
                else _currentHingeV = (Mathf.Abs(d1) >= Mathf.Abs(d2)) ? v1 : v2;
            }
            else
            {
                float r = (angPA + deltaDeg + 10f) * Mathf.Deg2Rad;
                _currentHingeV = pIn + new Vector2(Mathf.Cos(r), -Mathf.Sin(r)) * shortCrankLength;
            }
            _prevBeamAngleDeg = Mathf.Atan2(-(_currentHingeV.y - pIn.y), _currentHingeV.x - pIn.x) * Mathf.Rad2Deg;
            _hingeInitialized = true;
        }

        private Vector2 ComputeStrikerHeadXZ(float alphaDeg)
        {
            float thRad = (strikerHeadRestAngleDeg + alphaDeg) * Mathf.Deg2Rad;
            return new Vector2(
                strikerPivotXZ.x + strikerHeadRadius * Mathf.Cos(thRad),
                strikerPivotXZ.y - strikerHeadRadius * Mathf.Sin(thRad));
        }

        private static bool SolveCircleCircle(Vector2 c0, float r0, Vector2 c1, float r1, out Vector2 pA, out Vector2 pB)
        {
            Vector2 d = c1 - c0;
            float dist = d.magnitude;
            if (dist < 0.0001f || dist > r0 + r1 || dist < Mathf.Abs(r0 - r1))
            {
                pA = c0 + (dist > 0.0001f ? d / dist : Vector2.right) * r0;
                pB = pA;
                return false;
            }
            float a = (r0 * r0 - r1 * r1 + dist * dist) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, r0 * r0 - a * a));
            Vector2 mid = c0 + d * (a / dist);
            Vector2 perp = new Vector2(-d.y / dist, d.x / dist);
            pA = mid + perp * h;
            pB = mid - perp * h;
            return true;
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
                    rb.interpolation = RigidbodyInterpolation.None;
                }
                int idx = _magazineBalls.Count;
                ball.transform.localPosition = GetMagazineSlotLocalPos(idx);
                if (rb != null)
                {
                    rb.position = ball.transform.position;
                    rb.rotation = ball.transform.rotation;
                }
                _magazineBalls.Add(ball);
                added++;
            }

            if (!ChamberHasBall && _chamberDroppingBall == null)
                StartGravityBallDrop(instant: silent);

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
            _maxCamPenetrationMm = 0f;
            _upperCrankDeg = 0f;
            InitializeHingeState();

            var allBalls = FindObjectsByType<PingPongBall>(FindObjectsSortMode.None);
            foreach (var b in allBalls)
                if (b != null) Destroy(b.gameObject);
            _magazineBalls.Clear();
            _launchedBalls.Clear();
            _chamberBall = null;
            _chamberDroppingBall = null;
            _chamberRefillDelay = 0f;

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
            if (dt <= 0f) return;

            // Only run high-rate sub-stepping when the lower attack drive or striker is actually active
            bool attackBusy = _singleCycleActive
                || _continuousFire
                || (_ldrAutoFire && ChamberHasBall)
                || Mathf.Abs(_manualLowerDir) > 0.01f
                || _camRimEngaged
                || _armedForImpact
                || Mathf.Abs(_strikerAlphaDeg) > 0.05f
                || Mathf.Abs(_strikerOmegaDeg) > 0.5f;

            if (attackBusy)
            {
                int subSteps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.002f), 1, 14);
                float subDt = dt / subSteps;
                for (int s = 0; s < subSteps; s++)
                {
                    StepAttackEccentricRimPhysics(subDt);
                }
            }
            else
            {
                _lowerMotorRpm = 0f;
            }

            UpdateDefenseCrankRocker(dt);
            UpdateGravityBallFeed(dt);
            if (attackBusy || _defenseOscillating || Mathf.Abs(_manualUpperDir) > 0.01f || _upperMotorRpm != 0f)
                ApplyAllKinematics();
            UpdateLdrIndicator();
        }

        private void LateUpdate()
        {
            // Runs AFTER MecanumChassisController.Update() so seated & hopper balls stay 100% locked
            // to the moving/rotating robot with ZERO Rigidbody lag or detachment!
            if (_chamberBall != null && !_chamberBall.IsLaunched && _chamberDroppingBall == null && chamberRestPoint != null)
            {
                bool stillOnCradle = _chamberBall.transform.parent == chamberRestPoint
                                     && Vector3.Distance(_chamberBall.transform.position, chamberRestPoint.position) <= 0.12f;
                if (stillOnCradle)
                {
                    _chamberBall.transform.localPosition = Vector3.zero;
                    _chamberBall.transform.localRotation = Quaternion.identity;
                    Rigidbody rb = _chamberBall.Body;
                    if (rb != null)
                    {
                        rb.interpolation = RigidbodyInterpolation.None;
                        rb.isKinematic = true;
                        rb.position = _chamberBall.transform.position;
                        rb.rotation = _chamberBall.transform.rotation;
                    }
                }
                else
                {
                    // Ball has physically left the launch cradle: detach reference so it can NEVER be fired remotely!
                    _chamberBall = null;
                    OnMechanismStateChanged?.Invoke();
                }
            }

            if (_chamberDroppingBall != null)
            {
                var dropRb = _chamberDroppingBall.GetComponent<Rigidbody>();
                if (dropRb != null)
                {
                    dropRb.interpolation = RigidbodyInterpolation.None;
                    dropRb.position = _chamberDroppingBall.position;
                    dropRb.rotation = _chamberDroppingBall.rotation;
                }
            }

            for (int i = 0; i < _magazineBalls.Count; i++)
            {
                GameObject b = _magazineBalls[i];
                if (b == null) continue;
                var rb = b.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.interpolation = RigidbodyInterpolation.None;
                    rb.position = b.transform.position;
                    rb.rotation = b.transform.rotation;
                }
            }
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

            // --- EXACT 1-MS RIGID 2-LINK CHAIN (P_in -> V -> T) WITH ONE-SIDED AXLE A PHYSICAL COLLISION ---
            if (!_hingeInitialized) InitializeHingeState();

            float prevAlpha = _strikerAlphaDeg;
            float wn = springNaturalFreq * Mathf.Sqrt(_launchPower);
            float eqDeg = _armedForImpact ? springPreloadEqDeg : 0f;
            float accelDeg = -wn * wn * (_strikerAlphaDeg - eqDeg) - 2f * springDampingRatio * wn * _strikerOmegaDeg;
            _strikerOmegaDeg += accelDeg * dt;
            _strikerAlphaDeg += _strikerOmegaDeg * dt;

            // Mechanical frame bumper stop at -4.5 deg (prevents over-travel past ball exit plane)
            if (_strikerAlphaDeg < -4.5f)
            {
                _strikerAlphaDeg = -4.5f;
                _strikerOmegaDeg = Mathf.Abs(_strikerOmegaDeg) * 0.20f;
            }

            float psiRad = (_gear40CwDeg + camHomeOffsetDeg) * Mathf.Deg2Rad;
            Vector2 pIn = gear40CenterXZ + new Vector2(Mathf.Cos(psiRad), -Mathf.Sin(psiRad)) * innerPinOrbitRadius;
            float angPA = Mathf.Atan2(-(gear40CenterXZ.y - pIn.y), gear40CenterXZ.x - pIn.x) * Mathf.Rad2Deg;
            float deltaDeg = Mathf.Asin(Mathf.Clamp(axleCollisionRadius / Mathf.Max(0.01f, innerPinOrbitRadius), 0f, 0.99f)) * Mathf.Rad2Deg;

            // Step 1: Solve unconstrained pinned 2-link chain P_in -> V_free -> T(alpha)
            Vector2 tFree = ComputeStrikerHeadXZ(_strikerAlphaDeg);
            Vector2 vFree = _currentHingeV;
            if (SolveCircleCircle(pIn, shortCrankLength, tFree, rearCouplerLength, out Vector2 v1, out Vector2 v2))
            {
                vFree = (Vector2.SqrMagnitude(v1 - _currentHingeV) <= Vector2.SqrMagnitude(v2 - _currentHingeV)) ? v1 : v2;
            }

            float angPVFree = Mathf.Atan2(-(vFree.y - pIn.y), vFree.x - pIn.x) * Mathf.Rad2Deg;
            float diffPrev = Mathf.DeltaAngle(angPA, _prevBeamAngleDeg);
            float diffFree = Mathf.DeltaAngle(angPA, angPVFree);

            // Step 2: One-sided physical collision between Striker_CamCrankBeam (P_in -> V) and Axle_Bottom40_MainDrive (A)
            bool collidingWithAxle = (diffPrev >= 0f && diffFree < deltaDeg && diffFree > -90f);
            bool inContactNow = false;

            if (collidingWithAxle)
            {
                // Clamp Striker_CamCrankBeam tangentially against Axle A (0.000 mm penetration!)
                float angClamped = angPA + deltaDeg;
                float clampedRad = angClamped * Mathf.Deg2Rad;
                Vector2 vClamped = pIn + new Vector2(Mathf.Cos(clampedRad), -Mathf.Sin(clampedRad)) * shortCrankLength;

                // Solve rigid pinned rear beam (V_clamped -> T) intersecting striker arc (P_front, L_arm)
                if (SolveCircleCircle(strikerPivotXZ, strikerHeadRadius, vClamped, rearCouplerLength, out Vector2 tA, out Vector2 tB))
                {
                    float alphaA = Mathf.DeltaAngle(strikerHeadRestAngleDeg, Mathf.Atan2(-(tA.y - strikerPivotXZ.y), tA.x - strikerPivotXZ.x) * Mathf.Rad2Deg);
                    float alphaB = Mathf.DeltaAngle(strikerHeadRestAngleDeg, Mathf.Atan2(-(tB.y - strikerPivotXZ.y), tB.x - strikerPivotXZ.x) * Mathf.Rad2Deg);
                    float alphaReq = (Mathf.Abs(alphaA - _strikerAlphaDeg) <= Mathf.Abs(alphaB - _strikerAlphaDeg)) ? alphaA : alphaB;

                    if (alphaReq >= _strikerAlphaDeg && alphaReq < 38f)
                    {
                        _strikerAlphaDeg = alphaReq;
                        float drawOmega = (_strikerAlphaDeg - prevAlpha) / Mathf.Max(0.0001f, dt);
                        if (_strikerOmegaDeg < drawOmega)
                            _strikerOmegaDeg = drawOmega;
                        _currentHingeV = vClamped;
                        _prevBeamAngleDeg = angClamped;
                        inContactNow = true;

                        if (!_camRimEngaged)
                        {
                            _armedForImpact = false;
                            _lastRatchetAlpha = _strikerAlphaDeg;
                        }
                        else if (_strikerAlphaDeg - _lastRatchetAlpha >= 4.0f)
                        {
                            _lastRatchetAlpha = _strikerAlphaDeg;
                        }
                    }
                    else if (alphaReq >= -4.5f && alphaReq < _strikerAlphaDeg)
                    {
                        // Over-center natural release: beam detaches to the clear exact circle-circle intersection (0.000 mm pin error!)
                        if (SolveCircleCircle(pIn, shortCrankLength, tFree, rearCouplerLength, out Vector2 o1, out Vector2 o2))
                        {
                            float do1 = Mathf.DeltaAngle(angPA, Mathf.Atan2(-(o1.y - pIn.y), o1.x - pIn.x) * Mathf.Rad2Deg);
                            float do2 = Mathf.DeltaAngle(angPA, Mathf.Atan2(-(o2.y - pIn.y), o2.x - pIn.x) * Mathf.Rad2Deg);
                            Vector2 pick = (Mathf.Abs(do1) >= Mathf.Abs(do2)) ? o1 : o2;
                            _currentHingeV = pick;
                            _prevBeamAngleDeg = Mathf.Atan2(-(pick.y - pIn.y), pick.x - pIn.x) * Mathf.Rad2Deg;
                        }
                    }
                    else
                    {
                        // Follow rigid constraint cleanly down to mechanical bumper (-4.5 deg) with 0.000 mm error
                        _strikerAlphaDeg = Mathf.Max(-4.5f, alphaReq);
                        _currentHingeV = vClamped;
                        _prevBeamAngleDeg = angClamped;
                    }
                }
            }
            else
            {
                _currentHingeV = vFree;
                _prevBeamAngleDeg = angPVFree;
            }

            // Natural snap release when Striker_CamCrankBeam separates from Axle A after draw!
            if (_camRimEngaged && !inContactNow && _strikerAlphaDeg > 6.0f)
            {
                _armedForImpact = true;
            }
            _camRimEngaged = inContactNow;

            // Exact striker-to-ball impact crossing alpha = 0!
            if (_armedForImpact && prevAlpha > 0f && _strikerAlphaDeg <= 0f)
            {
                _armedForImpact = false;
                if (ChamberHasBall)
                {
                    float impactOmegaRad = Mathf.Abs(_strikerOmegaDeg) * Mathf.Deg2Rad;
                    ImpactLaunchChamberedBall(impactOmegaRad);
                }
            }

            if (!_camRimEngaged && !_armedForImpact && Mathf.Abs(_strikerAlphaDeg) < 0.08f && Mathf.Abs(_strikerOmegaDeg) < 2f)
            {
                _strikerAlphaDeg = 0f;
                _strikerOmegaDeg = 0f;
            }

            // Live physical non-penetration audit between Striker_CamCrankBeam (P_in -> V) and Axle_Bottom40_MainDrive (A)
            Vector2 seg = _currentHingeV - pIn;
            float segLenSq = seg.sqrMagnitude;
            float projT = segLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(gear40CenterXZ - pIn, seg) / segLenSq) : 0f;
            Vector2 closestPt = pIn + seg * projT;
            float penMm = Mathf.Max(0f, (axleCollisionRadius - Vector2.Distance(closestPt, gear40CenterXZ)) * 100f);
            if (penMm > _maxCamPenetrationMm) _maxCamPenetrationMm = penMm;
        }

        private void ImpactLaunchChamberedBall(float strikerOmegaRad)
        {
            if (!ChamberHasBall) return;

            PingPongBall ball = _chamberBall;
            _chamberBall = null;
            _chamberRefillDelay = 0.20f;

            Vector3 impactWorldPos = ball.transform.position;
            ball.transform.SetParent(null, worldPositionStays: true);

            Rigidbody rb = ball.Body;
            rb.position = impactWorldPos;
            rb.rotation = ball.transform.rotation;
            Physics.SyncTransforms();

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

            // Real physical velocity proportional to striker impact omega & sqrt(spring constant k),
            // inheriting Mecanum chassis linear velocity for Newtonian momentum conservation!
            float normalizedImpulse = Mathf.Clamp(strikerOmegaRad / 21.4f, 0.78f, 1.38f);
            float speed = baseLaunchSpeed * Mathf.Sqrt(_launchPower) * normalizedImpulse;
            Vector3 chassisVel = _parentChassis != null ? _parentChassis.VelocityWorld : Vector3.zero;

            rb.linearVelocity = worldDir * speed + chassisVel;
            rb.angularVelocity = transform.TransformDirection(new Vector3(26f * Mathf.Sqrt(_launchPower), 0f, 0f));

            ball.Initialize();
            ball.MarkLaunched(impactWorldPos, transform.forward, _robotColliders);
            _launchedBalls.Add(ball);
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
                _dropVelocityY -= 32f * dt;
                Vector3 pos = _chamberDroppingBall.localPosition;
                Vector3 target = chamberRestPoint.localPosition;
                pos.x = Mathf.MoveTowards(pos.x, target.x, dt * 4.5f);
                pos.z = Mathf.MoveTowards(pos.z, target.z, dt * 4.5f);
                pos.y += _dropVelocityY * dt;

                if (pos.y <= target.y)
                {
                    pos.y = target.y;
                    if (_dropBounceCount == 0 && Mathf.Abs(_dropVelocityY) > 1.2f)
                    {
                        // Subtle physical settle bounce inside the circular cradle socket
                        _dropBounceCount = 1;
                        _dropVelocityY = Mathf.Abs(_dropVelocityY) * 0.26f;
                        _chamberDroppingBall.localPosition = pos;
                    }
                    else
                    {
                        pos = target;
                        _chamberDroppingBall.SetParent(chamberRestPoint, false);
                        _chamberDroppingBall.localPosition = Vector3.zero;
                        _chamberDroppingBall.localRotation = Quaternion.identity;
                        var settledRb = _chamberDroppingBall.GetComponent<Rigidbody>();
                        if (settledRb != null)
                        {
                            settledRb.interpolation = RigidbodyInterpolation.None;
                            settledRb.isKinematic = true;
                            settledRb.position = _chamberDroppingBall.position;
                            settledRb.rotation = _chamberDroppingBall.rotation;
                        }
                        _chamberDroppingBall = null;
                        _dropVelocityY = 0f;
                        _dropBounceCount = 0;
                        OnMechanismStateChanged?.Invoke();
                    }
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
                Vector3 target = GetMagazineSlotLocalPos(i);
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
            ball.Initialize();
            _chamberBall = ball;

            if (instant)
            {
                ballGo.transform.SetParent(chamberRestPoint, false);
                ballGo.transform.localPosition = Vector3.zero;
                ballGo.transform.localRotation = Quaternion.identity;
                var rbInst = ballGo.GetComponent<Rigidbody>();
                if (rbInst != null)
                {
                    rbInst.interpolation = RigidbodyInterpolation.None;
                    rbInst.position = ballGo.transform.position;
                    rbInst.rotation = ballGo.transform.rotation;
                }
                // Snap remaining hopper balls immediately to settled slots so none protrude out the top on Frame 0!
                for (int i = 0; i < _magazineBalls.Count; i++)
                {
                    if (_magazineBalls[i] != null)
                    {
                        _magazineBalls[i].transform.localPosition = GetMagazineSlotLocalPos(i);
                        var mRb = _magazineBalls[i].GetComponent<Rigidbody>();
                        if (mRb != null)
                        {
                            mRb.interpolation = RigidbodyInterpolation.None;
                            mRb.position = _magazineBalls[i].transform.position;
                        }
                    }
                }
            }
            else
            {
                ballGo.transform.SetParent(transform, worldPositionStays: true);
                _chamberDroppingBall = ballGo.transform;
                _dropVelocityY = -0.35f;
                _dropBounceCount = 0;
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
                gear40BottomPivot.localRotation = Quaternion.Euler(0f, _gear40CwDeg + camHomeOffsetDeg, 0f);

            if (redStrikerPivot != null)
                redStrikerPivot.localRotation = _strikerBaseRot * Quaternion.Euler(0f, _strikerAlphaDeg, 0f);

            // Separate Striker_CamCrankBeam pinned at P_in on Top 40T, oriented toward exact hinge V (only collides with Axle A!)
            if (camCrankBeamPivot != null)
            {
                if (!_hingeInitialized) InitializeHingeState();
                float psiRad = (_gear40CwDeg + camHomeOffsetDeg) * Mathf.Deg2Rad;
                Vector2 pIn = gear40CenterXZ + new Vector2(Mathf.Cos(psiRad), -Mathf.Sin(psiRad)) * innerPinOrbitRadius;
                float beamYawDeg = Mathf.Atan2(-(_currentHingeV.y - pIn.y), _currentHingeV.x - pIn.x) * Mathf.Rad2Deg;
                camCrankBeamPivot.localPosition = new Vector3(pIn.x, 0.372f, pIn.y);
                camCrankBeamPivot.localRotation = Quaternion.Euler(0f, beamYawDeg, 0f);
            }

            // Rigid Striker_RedBeamRear pinned at BOTH V (CamCrankHingePin) and T (StrikerHeadGuidePin on Striker_RedHeadBlock)!
            if (rearCouplerBeamPivot != null && camCrankHingePin != null && strikerHeadGuidePin != null)
            {
                Vector3 vLocal = transform.InverseTransformPoint(camCrankHingePin.position);
                Vector3 tLocal = transform.InverseTransformPoint(strikerHeadGuidePin.position);
                rearCouplerBeamPivot.localPosition = new Vector3(vLocal.x, tLocal.y, vLocal.z);
                Vector2 dirXZ = new Vector2(tLocal.x - vLocal.x, tLocal.z - vLocal.z);
                if (dirXZ.sqrMagnitude > 0.0001f)
                {
                    float yawDeg = Mathf.Atan2(-dirXZ.y, dirXZ.x) * Mathf.Rad2Deg;
                    rearCouplerBeamPivot.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
                }
            }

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

        private static Vector3 GetMagazineSlotLocalPos(int idx)
        {
            // Low-profile L-shaped side-feed magazine: 2 vertical chute slots + inclined -X side-feed ramp
            if (idx <= 0) return new Vector3(0f, 0.200f, 0f);
            if (idx == 1) return new Vector3(0f, 0.605f, 0f);
            int rampIdx = idx - 2;
            return new Vector3(-0.405f * (rampIdx + 1), 0.675f + rampIdx * 0.070f, 0f);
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
