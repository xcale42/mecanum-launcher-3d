using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Team 14 Mecanum 4-wheel omnidirectional chassis controller.
    /// Uses the exact inverse-kinematics mixing equations from mecanum.ino:
    ///   FL = y + x + r
    ///   FR = y - x - r
    ///   RL = y - x + r
    ///   RR = y + x - r
    /// Drives smooth holonomic chassis motion (forward/back, pure sideways strafe,
    /// diagonal, and in-place yaw spin) while spinning all 4 angled-roller Mecanum wheels accurately.
    /// </summary>
    public class MecanumChassisController : MonoBehaviour
    {
        [Header("Wheel Transforms (Rotate around local X)")]
        [SerializeField] private Transform wheelFL;
        [SerializeField] private Transform wheelFR;
        [SerializeField] private Transform wheelRL;
        [SerializeField] private Transform wheelRR;

        [Header("Status LED Renderers (Optional)")]
        [SerializeField] private Renderer espLedRenderer;

        [Header("Drive Parameters")]
        [SerializeField] private float maxLinearSpeed = 3.2f;    // Unity units/s (32 cm/s at 10x scale)
        [SerializeField] private float maxYawSpeedDeg = 95f;     // deg/s
        [SerializeField] private float wheelRadius = 0.34f;      // 68mm Mecanum wheel at 10x scale
        [SerializeField] private float accelRate = 7.5f;
        [SerializeField] private Vector2 arenaHalfExtents = new Vector2(120f, 120f);

        private Vector3 _initialPos;
        private Quaternion _initialRot;

        private float _targetX; // +right strafe
        private float _targetY; // +forward (+Z)
        private float _targetR; // +clockwise yaw
        private float _curX;
        private float _curY;
        private float _curR;

        private bool _chassisLocked;
        private float _wheelFLDeg, _wheelFRDeg, _wheelRLDeg, _wheelRRDeg;
        private float _rpmFL, _rpmFR, _rpmRL, _rpmRR;

        public bool ChassisLocked => _chassisLocked;
        public float RpmFL => _rpmFL;
        public float RpmFR => _rpmFR;
        public float RpmRL => _rpmRL;
        public float RpmRR => _rpmRR;
        public Vector3 VelocityWorld { get; private set; }

        public void BindWheels(Transform fl, Transform fr, Transform rl, Transform rr, Renderer espLed = null)
        {
            wheelFL = fl;
            wheelFR = fr;
            wheelRL = rl;
            wheelRR = rr;
            espLedRenderer = espLed;
        }

        private void Awake()
        {
            _initialPos = transform.position;
            _initialRot = transform.rotation;
        }

        public void SetDriveInput(float strafeX, float forwardY, float rotateR)
        {
            _targetX = Mathf.Clamp(strafeX, -1f, 1f);
            _targetY = Mathf.Clamp(forwardY, -1f, 1f);
            _targetR = Mathf.Clamp(rotateR, -1f, 1f);
        }

        public void SetChassisLocked(bool locked)
        {
            _chassisLocked = locked;
            if (_chassisLocked)
            {
                _curX = _curY = _curR = 0f;
                VelocityWorld = Vector3.zero;
            }
        }

        public void ResetPose()
        {
            _targetX = _targetY = _targetR = 0f;
            _curX = _curY = _curR = 0f;
            VelocityWorld = Vector3.zero;
            transform.SetPositionAndRotation(_initialPos, _initialRot);
            Physics.SyncTransforms();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float blend = 1f - Mathf.Exp(-accelRate * dt);
            _curX = Mathf.Lerp(_curX, _targetX, blend);
            _curY = Mathf.Lerp(_curY, _targetY, blend);
            _curR = Mathf.Lerp(_curR, _targetR, blend);

            if (Mathf.Abs(_curX) < 0.004f) _curX = 0f;
            if (Mathf.Abs(_curY) < 0.004f) _curY = 0f;
            if (Mathf.Abs(_curR) < 0.004f) _curR = 0f;

            // Exact Team 14 Mecanum wheel mixing from mecanum.ino
            float mFL = _curY + _curX + _curR;
            float mFR = _curY - _curX - _curR;
            float mRL = _curY - _curX + _curR;
            float mRR = _curY + _curX - _curR;

            float maxMag = Mathf.Max(1f, Mathf.Max(Mathf.Max(Mathf.Abs(mFL), Mathf.Abs(mFR)), Mathf.Max(Mathf.Abs(mRL), Mathf.Abs(mRR))));
            mFL /= maxMag;
            mFR /= maxMag;
            mRL /= maxMag;
            mRR /= maxMag;

            // Even when chassis is locked (for wheel-spin inspection on bench!), wheels still show live kinematics!
            float maxWheelDegPerSec = (maxLinearSpeed / Mathf.Max(0.05f, wheelRadius)) * Mathf.Rad2Deg;
            _wheelFLDeg += mFL * maxWheelDegPerSec * dt;
            _wheelFRDeg += mFR * maxWheelDegPerSec * dt;
            _wheelRLDeg += mRL * maxWheelDegPerSec * dt;
            _wheelRRDeg += mRR * maxWheelDegPerSec * dt;

            _rpmFL = mFL * (maxWheelDegPerSec / 6f);
            _rpmFR = mFR * (maxWheelDegPerSec / 6f);
            _rpmRL = mRL * (maxWheelDegPerSec / 6f);
            _rpmRR = mRR * (maxWheelDegPerSec / 6f);

            if (wheelFL != null) wheelFL.localRotation = Quaternion.Euler(_wheelFLDeg, 0f, 0f);
            if (wheelFR != null) wheelFR.localRotation = Quaternion.Euler(_wheelFRDeg, 0f, 0f);
            if (wheelRL != null) wheelRL.localRotation = Quaternion.Euler(_wheelRLDeg, 0f, 0f);
            if (wheelRR != null) wheelRR.localRotation = Quaternion.Euler(_wheelRRDeg, 0f, 0f);

            if (!_chassisLocked && (Mathf.Abs(_curX) > 0f || Mathf.Abs(_curY) > 0f || Mathf.Abs(_curR) > 0f))
            {
                // Local +Z = Robot Forward (Photo 1 的後方 / firing direction), Local +X = Robot Right
                Vector3 localVel = new Vector3(_curX, 0f, _curY) * maxLinearSpeed;
                Vector3 worldVel = transform.TransformDirection(localVel);
                VelocityWorld = worldVel;

                Vector3 nextPos = transform.position + worldVel * dt;
                nextPos.x = Mathf.Clamp(nextPos.x, -arenaHalfExtents.x, arenaHalfExtents.x);
                nextPos.z = Mathf.Clamp(nextPos.z, -arenaHalfExtents.y, arenaHalfExtents.y);
                nextPos.y = _initialPos.y;
                transform.position = nextPos;

                transform.Rotate(0f, _curR * maxYawSpeedDeg * dt, 0f, Space.Self);
                Physics.SyncTransforms();
            }
            else
            {
                VelocityWorld = Vector3.zero;
            }
        }
    }
}
