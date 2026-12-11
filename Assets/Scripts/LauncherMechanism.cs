using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Simulates the dual-motor LEGO Technic + blue corrugated PP ping-pong launcher
    /// faithfully matched to all 3 reference photos:
    ///   - Lower horizontal TT motor -> helical worm gear -> twin stacked 40T gray gears + winch cam
    ///     -> pulls twin red Technic striker beams against dynamic coiled steel spring -> snap launch!
    ///   - Upper vertical TT motor -> translucent white taped cam gear -> medium gray spur gear
    ///     -> spoked crank wheel -> black connecting rod -> blue/black top Technic rockers
    ///     -> internal blue escapement gate releasing one ping-pong ball from the vertical magazine!
    /// </summary>
    public class LauncherMechanism : MonoBehaviour
    {
        [Header("Prefabs & Audio/VFX")]
        [SerializeField] private GameObject ballPrefab;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private LauncherVfx vfxController;
        [SerializeField] private CinemachineImpulseSource fireImpulseSource;

        [Header("Lower Launch Assembly Transforms")]
        [SerializeField] private Transform wormGearTransform;
        [SerializeField] private Transform gear40LowerTransform;
        [SerializeField] private Transform gear40UpperTransform;
        [SerializeField] private Transform lowerAmberCamTransform;
        [SerializeField] private Transform lowerWinchPinTransform;
        [SerializeField] private Transform strikerAssemblyTransform;
        [SerializeField] private Transform strikerWireHookTransform;
        [SerializeField] private Transform winchWireMeshTransform;
        [SerializeField] private DynamicCoilSpring coilSpring;

        [Header("Upper Feed Assembly Transforms")]
        [SerializeField] private Transform upperWhiteCamTransform;
        [SerializeField] private Transform upperGrayGearTransform;
        [SerializeField] private Transform upperSpokedWheelTransform;
        [SerializeField] private Transform upperCrankPinTransform;
        [SerializeField] private Transform blueRockerPivotTransform;
        [SerializeField] private Transform blueRockerPinTransform;
        [SerializeField] private Transform blackRockerPivotTransform;
        [SerializeField] private Transform blackConnectingRodTransform;
        [SerializeField] private Transform internalFeedGateTransform;

        [Header("Magazine & Launch Points")]
        [SerializeField] private Transform magazineStackOrigin;
        [SerializeField] private Transform chamberRestPoint;
        [SerializeField] private Transform muzzleExitPoint;
        [SerializeField] private Renderer[] cutawayWallRenderers;
        [SerializeField] private Material opaqueBlueMaterial;
        [SerializeField] private Material xrayBlueMaterial;

        [Header("Tuning")]
        [SerializeField] private int maxMagazineCapacity = 4;
        [SerializeField] private float strikerRetractStroke = 0.44f;
        [SerializeField] private float cockDuration = 0.85f;
        [SerializeField] private float feedCycleDuration = 0.68f;
        [SerializeField] private float baseLaunchSpeed = 13.6f;
        [SerializeField] private float launchElevationDeg = 14.5f;

        public event Action<PingPongBall> OnBallLaunched;
        public event Action OnBallFed;
        public event Action OnMagazineRefilled;

        // Public telemetry for HUD & verification
        public float Charge01 => _charge01;
        public int MagazineCount => _magazineBalls.Count;
        public int MaxMagazineCapacity => maxMagazineCapacity;
        public bool ChamberHasBall => _chamberBall != null && !_chamberBall.IsLaunched;
        public bool IsCocking => _lowerState == LowerState.Cocking;
        public bool IsFeeding => _feedActive;
        public bool RapidFireEnabled => _rapidFire;
        public bool CutawayEnabled => _cutawayEnabled;
        public float LaunchPowerMultiplier => _launchPower;
        public float LowerMotorRpm => _lowerMotorRpm;
        public float UpperMotorRpm => _upperMotorRpm;
        public float WormAngleDeg => _wormAngleDeg;
        public float UpperCamAngleDeg => _upperCamAngleDeg;

        private enum LowerState { Idle, Cocking, Snapping, Recovering }

        private LowerState _lowerState = LowerState.Idle;
        private float _charge01;
        private float _snapTimer;
        private float _recoverTimer;
        private float _lastRatchetCharge;

        private bool _feedActive;
        private float _feedProgress;
        private bool _ballDroppedThisCycle;

        private bool _autoSequenceQueued;
        private bool _rapidFire;
        private float _rapidCooldown;
        private bool _cutawayEnabled;
        private float _launchPower = 1.0f;

        private float _manualLowerInput;
        private float _manualUpperInput;

        private float _wormAngleDeg;
        private float _gear40AngleDeg;
        private float _upperCamAngleDeg;
        private float _lowerMotorRpm;
        private float _upperMotorRpm;

        private Vector3 _strikerBaseLocalPos;
        private Quaternion _strikerBaseLocalRot;
        private Quaternion _blueRockerBaseRot;
        private Quaternion _blackRockerBaseRot;
        private Quaternion _feedGateBaseRot;

        private readonly List<GameObject> _magazineBalls = new List<GameObject>();
        private PingPongBall _chamberBall;
        private Transform _chamberDroppingBall;
        private float _chamberDropT;
        private Vector3 _chamberDropStartPos;

        public void BindParts(
            GameObject ballPref,
            LauncherAudio audioCtrl,
            LauncherVfx vfxCtrl,
            CinemachineImpulseSource impulse,
            Transform wormGear,
            Transform gear40Low,
            Transform gear40Up,
            Transform lowerCam,
            Transform lowerPin,
            Transform striker,
            Transform strikerHook,
            Transform winchWire,
            DynamicCoilSpring spring,
            Transform upperCam,
            Transform upperGrayGear,
            Transform spokedWheel,
            Transform crankPin,
            Transform blueRocker,
            Transform bluePin,
            Transform blackRocker,
            Transform connectingRod,
            Transform feedGate,
            Transform magOrigin,
            Transform chamberPt,
            Transform muzzlePt,
            Renderer[] cutawayWalls,
            Material opaqueBlue,
            Material xrayBlue)
        {
            ballPrefab = ballPref;
            audioController = audioCtrl;
            vfxController = vfxCtrl;
            fireImpulseSource = impulse;

            wormGearTransform = wormGear;
            gear40LowerTransform = gear40Low;
            gear40UpperTransform = gear40Up;
            lowerAmberCamTransform = lowerCam;
            lowerWinchPinTransform = lowerPin;
            strikerAssemblyTransform = striker;
            strikerWireHookTransform = strikerHook;
            winchWireMeshTransform = winchWire;
            coilSpring = spring;

            upperWhiteCamTransform = upperCam;
            upperGrayGearTransform = upperGrayGear;
            upperSpokedWheelTransform = spokedWheel;
            upperCrankPinTransform = crankPin;
            blueRockerPivotTransform = blueRocker;
            blueRockerPinTransform = bluePin;
            blackRockerPivotTransform = blackRocker;
            blackConnectingRodTransform = connectingRod;
            internalFeedGateTransform = feedGate;

            magazineStackOrigin = magOrigin;
            chamberRestPoint = chamberPt;
            muzzleExitPoint = muzzlePt;
            cutawayWallRenderers = cutawayWalls;
            opaqueBlueMaterial = opaqueBlue;
            xrayBlueMaterial = xrayBlue;
        }

        private void Awake()
        {
            CacheBasePoses();
        }

        private void Start()
        {
            CacheBasePoses();
            RefillMagazine(silent: true);
            // Pre-seat one ball in the chamber so player can fire immediately on first press!
            DropOneBallIntoChamber(instant: true);
            ApplyMechanicalPoses();
        }

        private void CacheBasePoses()
        {
            if (strikerAssemblyTransform != null && _strikerBaseLocalPos == Vector3.zero)
            {
                _strikerBaseLocalPos = strikerAssemblyTransform.localPosition;
                _strikerBaseLocalRot = strikerAssemblyTransform.localRotation;
            }
            if (blueRockerPivotTransform != null && _blueRockerBaseRot == default)
                _blueRockerBaseRot = blueRockerPivotTransform.localRotation;
            if (blackRockerPivotTransform != null && _blackRockerBaseRot == default)
                _blackRockerBaseRot = blackRockerPivotTransform.localRotation;
            if (internalFeedGateTransform != null && _feedGateBaseRot == default)
                _feedGateBaseRot = internalFeedGateTransform.localRotation;
        }

        // -------------------- Player / UI / API Commands --------------------

        public void SetLaunchPower(float multiplier)
        {
            _launchPower = Mathf.Clamp(multiplier, 0.6f, 1.4f);
        }

        public void SetRapidFire(bool enabled)
        {
            _rapidFire = enabled;
            if (_rapidFire)
                _rapidCooldown = 0.05f;
        }

        public void SetCutaway(bool enabled)
        {
            _cutawayEnabled = enabled;
            if (cutawayWallRenderers == null) return;
            Material targetMat = _cutawayEnabled ? xrayBlueMaterial : opaqueBlueMaterial;
            if (targetMat == null) return;
            foreach (var r in cutawayWallRenderers)
            {
                if (r != null) r.sharedMaterial = targetMat;
            }
        }

        public void SetManualLowerMotor(float dir)
        {
            _manualLowerInput = Mathf.Clamp(dir, -1f, 1f);
        }

        public void SetManualUpperMotor(float dir)
        {
            _manualUpperInput = Mathf.Clamp(dir, -1f, 1f);
        }

        /// <summary>
        /// Triggers the lower TT motor to cock the red Technic striker against the coil spring and snap-fire!
        /// </summary>
        public bool TriggerFireCycle()
        {
            if (_lowerState == LowerState.Snapping || _lowerState == LowerState.Recovering)
                return false;

            if (_lowerState == LowerState.Idle)
            {
                _lowerState = LowerState.Cocking;
                _lastRatchetCharge = _charge01;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Triggers the upper vertical TT motor cam-crank linkage to open the escapement gate and drop one ball.
        /// </summary>
        public bool TriggerFeedCycle()
        {
            if (_feedActive) return false;
            _feedActive = true;
            _feedProgress = 0f;
            _ballDroppedThisCycle = false;
            return true;
        }

        /// <summary>
        /// One-button auto sequence: feeds a ball if chamber is empty, then cocks and fires!
        /// </summary>
        public void TriggerAutoFeedAndFire()
        {
            if (!ChamberHasBall && _chamberDroppingBall == null)
            {
                if (_magazineBalls.Count == 0)
                    RefillMagazine();
                TriggerFeedCycle();
                _autoSequenceQueued = true;
            }
            else
            {
                TriggerFireCycle();
            }
        }

        public void RefillMagazine(bool silent = false)
        {
            if (ballPrefab == null || magazineStackOrigin == null) return;
            int added = 0;
            while (_magazineBalls.Count < maxMagazineCapacity)
            {
                GameObject ball = Instantiate(ballPrefab, magazineStackOrigin);
                ball.name = $"MagBall_{_magazineBalls.Count + 1}";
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

            if (added > 0 && !silent)
            {
                if (audioController != null) audioController.PlayFeedDrop();
                OnMagazineRefilled?.Invoke();
            }
        }

        public void ResetMechanism()
        {
            _lowerState = LowerState.Idle;
            _charge01 = 0f;
            _feedActive = false;
            _feedProgress = 0f;
            _autoSequenceQueued = false;
            _rapidFire = false;
            _manualLowerInput = 0f;
            _manualUpperInput = 0f;

            // Clear any loose launched balls in scene
            var allBalls = FindObjectsByType<PingPongBall>(FindObjectsSortMode.None);
            foreach (var b in allBalls)
            {
                if (b != null) Destroy(b.gameObject);
            }
            _magazineBalls.Clear();
            _chamberBall = null;
            _chamberDroppingBall = null;

            RefillMagazine(silent: true);
            DropOneBallIntoChamber(instant: true);
            ApplyMechanicalPoses();
        }

        // -------------------- Per-Frame Kinematics & Physics --------------------

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                if (audioController != null) audioController.UpdateMotorLoops(0f, 0f, 0f);
                return;
            }

            UpdateLowerMotor(dt);
            UpdateUpperMotor(dt);
            UpdateChamberDropAnimation(dt);
            UpdateMagazineStackSettling(dt);
            UpdateAutoAndRapidSequences(dt);
            ApplyMechanicalPoses();

            if (audioController != null)
            {
                audioController.UpdateMotorLoops(_lowerMotorRpm / 180f, _upperMotorRpm / 160f, Time.timeScale);
            }
        }

        private void UpdateLowerMotor(float dt)
        {
            _lowerMotorRpm = 0f;

            if (_lowerState == LowerState.Cocking)
            {
                float rate = 1f / Mathf.Max(0.2f, cockDuration);
                _charge01 = Mathf.Min(1f, _charge01 + dt * rate);
                _lowerMotorRpm = 175f;

                // Worm spins fast (720 deg/sec), twin 40T gears turn at 1:12 worm reduction!
                _wormAngleDeg += 760f * dt;
                _gear40AngleDeg += (760f / 12f) * dt;

                if (_charge01 - _lastRatchetCharge >= 0.24f)
                {
                    _lastRatchetCharge = _charge01;
                    if (audioController != null) audioController.PlaySpringTick(_charge01);
                }

                if (_charge01 >= 1f)
                {
                    BeginSnapRelease();
                }
            }
            else if (_lowerState == LowerState.Snapping)
            {
                const float snapDuration = 0.058f;
                _snapTimer += dt;
                float u = Mathf.Clamp01(_snapTimer / snapDuration);
                // Violent spring-accelerated forward snap
                _charge01 = 1f - u * u;
                if (u >= 1f)
                {
                    _charge01 = 0f;
                    _lowerState = LowerState.Recovering;
                    _recoverTimer = 0f;
                    LaunchChamberedBall();
                }
            }
            else if (_lowerState == LowerState.Recovering)
            {
                const float recoverDuration = 0.24f;
                _recoverTimer += dt;
                // Damped spring rebound oscillation
                float u = Mathf.Clamp01(_recoverTimer / recoverDuration);
                _charge01 = Mathf.Sin(u * Mathf.PI * 2.5f) * 0.09f * (1f - u);
                if (u >= 1f)
                {
                    _charge01 = 0f;
                    _lowerState = LowerState.Idle;
                }
            }
            else if (Mathf.Abs(_manualLowerInput) > 0.01f)
            {
                // Direct manual lower TT motor jog!
                float dir = _manualLowerInput;
                _lowerMotorRpm = 165f * dir;
                _wormAngleDeg += 680f * dir * dt;
                _gear40AngleDeg += (680f / 12f) * dir * dt;
                _charge01 = Mathf.Clamp01(_charge01 + dir * dt * 0.95f);

                if (_charge01 >= 0.995f && dir > 0f)
                {
                    BeginSnapRelease();
                }
            }
        }

        private void BeginSnapRelease()
        {
            _lowerState = LowerState.Snapping;
            _snapTimer = 0f;
            if (audioController != null)
                audioController.PlayStrikerFire(Mathf.InverseLerp(0.6f, 1.4f, _launchPower));
            if (fireImpulseSource != null)
                fireImpulseSource.GenerateImpulse(new Vector3(-0.08f, -0.05f, 0.04f) * _launchPower);
            if (vfxController != null && muzzleExitPoint != null)
                vfxController.EmitMuzzleSnap(muzzleExitPoint.position, muzzleExitPoint.right);
        }

        private void LaunchChamberedBall()
        {
            if (_chamberBall == null || _chamberBall.IsLaunched) return;

            PingPongBall ball = _chamberBall;
            _chamberBall = null;

            ball.transform.SetParent(null, worldPositionStays: true);
            if (muzzleExitPoint != null)
                ball.transform.position = muzzleExitPoint.position;

            Rigidbody rb = ball.Body;
            rb.isKinematic = false;
            rb.detectCollisions = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            // Compute realistic ballistic launch vector (+X forward, slight +Y arc, tiny authentic mechanical scatter)
            float rad = launchElevationDeg * Mathf.Deg2Rad;
            float speed = baseLaunchSpeed * _launchPower * UnityEngine.Random.Range(0.97f, 1.03f);
            float yawSpread = UnityEngine.Random.Range(-1.8f, 1.8f) * Mathf.Deg2Rad;
            Vector3 localDir = new Vector3(
                Mathf.Cos(rad) * Mathf.Cos(yawSpread),
                Mathf.Sin(rad),
                Mathf.Sin(yawSpread));
            Vector3 worldDir = transform.TransformDirection(localDir).normalized;

            rb.linearVelocity = worldDir * speed;
            // Realistic slight backspin from the striker hitting slightly below center
            rb.angularVelocity = transform.TransformDirection(new Vector3(0f, 0f, 16f * _launchPower));

            ball.Initialize(audioController, vfxController);
            ball.MarkLaunched(muzzleExitPoint != null ? muzzleExitPoint.position : transform.position);
            OnBallLaunched?.Invoke(ball);
        }

        private void UpdateUpperMotor(float dt)
        {
            _upperMotorRpm = 0f;

            if (_feedActive)
            {
                float rate = 1f / Mathf.Max(0.25f, feedCycleDuration);
                _feedProgress += dt * rate;
                _upperMotorRpm = 148f;
                // One full 360-degree revolution of the crank wheel per feed cycle
                _upperCamAngleDeg += 360f * rate * dt;

                if (!_ballDroppedThisCycle && _feedProgress >= 0.45f)
                {
                    _ballDroppedThisCycle = true;
                    DropOneBallIntoChamber(instant: false);
                }

                if (_feedProgress >= 1f)
                {
                    _feedActive = false;
                    _feedProgress = 0f;
                }
            }
            else if (Mathf.Abs(_manualUpperInput) > 0.01f)
            {
                float dir = _manualUpperInput;
                _upperMotorRpm = 140f * dir;
                float prevTurns = Mathf.Floor(_upperCamAngleDeg / 360f);
                _upperCamAngleDeg += 260f * dir * dt;
                float newTurns = Mathf.Floor(_upperCamAngleDeg / 360f);
                if (newTurns > prevTurns && !ChamberHasBall && _chamberDroppingBall == null)
                {
                    DropOneBallIntoChamber(instant: false);
                }
            }
        }

        private void DropOneBallIntoChamber(bool instant)
        {
            if (ChamberHasBall || _chamberDroppingBall != null) return;
            if (_magazineBalls.Count == 0 || chamberRestPoint == null) return;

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
                _chamberDroppingBall = ballGo.transform;
                _chamberDropStartPos = ballGo.transform.position;
                _chamberDropT = 0f;
                if (audioController != null) audioController.PlayFeedDrop();
                OnBallFed?.Invoke();
            }
        }

        private void UpdateChamberDropAnimation(float dt)
        {
            if (_chamberDroppingBall == null || chamberRestPoint == null) return;

            _chamberDropT += dt / 0.22f;
            float u = Mathf.Clamp01(_chamberDropT);
            // Gravity-like acceleration with tiny bounce settle in the blue corrugated cradle
            float yCurve = u < 0.78f
                ? (u / 0.78f) * (u / 0.78f)
                : 1f - Mathf.Sin(((u - 0.78f) / 0.22f) * Mathf.PI) * 0.14f;

            Vector3 target = chamberRestPoint.position;
            Vector3 pos = Vector3.Lerp(_chamberDropStartPos, target, u);
            pos.y = Mathf.Lerp(_chamberDropStartPos.y, target.y, yCurve);
            _chamberDroppingBall.position = pos;

            if (u >= 1f)
            {
                _chamberDroppingBall.SetParent(chamberRestPoint, false);
                _chamberDroppingBall.localPosition = Vector3.zero;
                _chamberDroppingBall = null;
            }
        }

        private void UpdateMagazineStackSettling(float dt)
        {
            for (int i = 0; i < _magazineBalls.Count; i++)
            {
                GameObject b = _magazineBalls[i];
                if (b == null) continue;
                Vector3 target = new Vector3(0f, i * 0.405f + 0.12f, 0f);
                b.transform.localPosition = Vector3.MoveTowards(b.transform.localPosition, target, dt * 3.8f);
            }
        }

        private void UpdateAutoAndRapidSequences(float dt)
        {
            if (_autoSequenceQueued)
            {
                if (ChamberHasBall && _chamberDroppingBall == null && !_feedActive && _lowerState == LowerState.Idle)
                {
                    _autoSequenceQueued = false;
                    TriggerFireCycle();
                }
            }

            if (_rapidFire)
            {
                if (_lowerState == LowerState.Idle && !_feedActive && _chamberDroppingBall == null)
                {
                    _rapidCooldown -= dt;
                    if (_rapidCooldown <= 0f)
                    {
                        if (!ChamberHasBall)
                        {
                            if (_magazineBalls.Count == 0)
                            {
                                _rapidFire = false;
                                return;
                            }
                            TriggerFeedCycle();
                            _rapidCooldown = 0.14f;
                        }
                        else
                        {
                            TriggerFireCycle();
                            _rapidCooldown = 0.22f;
                        }
                    }
                }
            }
        }

        private void ApplyMechanicalPoses()
        {
            // 1. Lower motor worm gear & twin stacked 40T gray spur gears & rear amber cam wheel
            if (wormGearTransform != null)
                wormGearTransform.localRotation = Quaternion.Euler(_wormAngleDeg, 0f, 0f);
            if (gear40LowerTransform != null)
                gear40LowerTransform.localRotation = Quaternion.Euler(0f, 0f, -_gear40AngleDeg);
            if (gear40UpperTransform != null)
                gear40UpperTransform.localRotation = Quaternion.Euler(0f, 0f, _gear40AngleDeg);
            if (lowerAmberCamTransform != null)
                lowerAmberCamTransform.localRotation = Quaternion.Euler(0f, 0f, -_gear40AngleDeg * 1.4f);

            // 2. Red twin-beam Technic striker arm slides back along -X with subtle cocking tilt
            if (strikerAssemblyTransform != null)
            {
                Vector3 retractOffset = new Vector3(-_charge01 * strikerRetractStroke, -_charge01 * 0.03f, 0f);
                strikerAssemblyTransform.localPosition = _strikerBaseLocalPos + retractOffset;
                strikerAssemblyTransform.localRotation = _strikerBaseLocalRot * Quaternion.Euler(0f, 0f, _charge01 * 6.5f);
            }

            // 3. Taut silver winch wire stretched between lower cam pin and rear of striker arm
            if (winchWireMeshTransform != null && lowerWinchPinTransform != null && strikerWireHookTransform != null)
            {
                Vector3 p0 = lowerWinchPinTransform.position;
                Vector3 p1 = strikerWireHookTransform.position;
                Vector3 diff = p1 - p0;
                float len = diff.magnitude;
                if (len > 0.005f)
                {
                    winchWireMeshTransform.position = (p0 + p1) * 0.5f;
                    winchWireMeshTransform.rotation = Quaternion.FromToRotation(Vector3.up, diff / len);
                    winchWireMeshTransform.localScale = new Vector3(0.011f, len * 0.5f, 0.011f);
                }
            }

            // 4. Dynamic coiled steel spring updates automatically in LateUpdate, also refresh immediately
            if (coilSpring != null)
                coilSpring.RebuildNow();

            // 5. Upper vertical motor -> white taped cam gear -> meshing gray gear -> spoked crank wheel
            if (upperWhiteCamTransform != null)
                upperWhiteCamTransform.localRotation = Quaternion.Euler(0f, 0f, _upperCamAngleDeg);
            if (upperGrayGearTransform != null)
                upperGrayGearTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCamAngleDeg * 1.55f);
            if (upperSpokedWheelTransform != null)
                upperSpokedWheelTransform.localRotation = Quaternion.Euler(0f, 0f, -_upperCamAngleDeg);

            // 6. Crank-rocker linkage: spoked wheel crank pin drives blue & black top Technic beams
            float crankWave = Mathf.Sin(_upperCamAngleDeg * Mathf.Deg2Rad); // -1..+1
            float rockerSwingDeg = crankWave * 16f;
            if (blueRockerPivotTransform != null)
                blueRockerPivotTransform.localRotation = _blueRockerBaseRot * Quaternion.Euler(0f, 0f, rockerSwingDeg);
            if (blackRockerPivotTransform != null)
                blackRockerPivotTransform.localRotation = _blackRockerBaseRot * Quaternion.Euler(0f, 0f, rockerSwingDeg * 0.85f);

            // Keep black vertical connecting rod EXACTLY pinned between rotating crank pin & blue rocker joint!
            if (blackConnectingRodTransform != null && upperCrankPinTransform != null && blueRockerPinTransform != null)
            {
                Vector3 bottom = upperCrankPinTransform.position;
                Vector3 top = blueRockerPinTransform.position;
                Vector3 rodVec = top - bottom;
                float rodLen = rodVec.magnitude;
                if (rodLen > 0.01f)
                {
                    blackConnectingRodTransform.position = (bottom + top) * 0.5f;
                    blackConnectingRodTransform.rotation = Quaternion.FromToRotation(Vector3.up, rodVec / rodLen);
                    blackConnectingRodTransform.localScale = new Vector3(0.036f, rodLen * 0.5f, 0.036f);
                }
            }

            // 7. Internal blue escapement feed gate swings open with crank wave
            if (internalFeedGateTransform != null)
            {
                float gateOpen01 = Mathf.Clamp01(Mathf.Sin(_feedProgress * Mathf.PI));
                if (!_feedActive) gateOpen01 = Mathf.Clamp01(crankWave) * 0.7f;
                internalFeedGateTransform.localRotation = _feedGateBaseRot * Quaternion.Euler(0f, 0f, -gateOpen01 * 58f);
            }
        }
    }
}
