using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LauncherSim
{
    /// <summary>
    /// Cinemachine 3.x orbital inspection camera that follows the Mecanum robot cleanly
    /// as it drives omnidirectionally, supports 360-degree drag orbit, scroll zoom,
    /// middle-drag pan, and 5 engineering presets matched to the user's diagram & 3 photos.
    /// </summary>
    public class LauncherCameraController : MonoBehaviour
    {
        [SerializeField] private CinemachineCamera cinemachineCamera;
        [SerializeField] private Transform followTarget;

        public enum CameraPreset
        {
            RobotOverview = 0,       // F1: Full 3/4 view of Mecanum chassis + upper Attack/Defense mechanism
            TopDownEccentricCam = 1, // F2: Top-down compound-bow eccentric 40T cam view (matches 未命名.png!)
            Photo1BaffleSide = 2,    // F3: Photo 1 (-Z side): blue defense shield, worm gear, twin 40T gears, white cam
            Photo3SpringSide = 3,    // F4: Photo 3 (+Z firing exit side): twin red striker, spring, spoked crank & rod
            Photo2RearMotors = 4     // F5: Photo 2 (-X side): vertical & horizontal TT motors, zip tie, worm gear
        }

        [Header("Orbit Limits")]
        [SerializeField] private float minDistance = 1.6f;
        [SerializeField] private float maxDistance = 13.0f;
        [SerializeField] private float minPitch = 5f;
        [SerializeField] private float maxPitch = 86f;
        [SerializeField] private float smoothRate = 9.5f;

        private Vector3 _localFocusOffset = new Vector3(0.05f, 1.35f, 0.05f);
        private Vector3 _currentLocalOffset = new Vector3(0.05f, 1.35f, 0.05f);
        private float _targetYaw = -36f;
        private float _currentYaw = -36f;
        private float _targetPitch = 24f;
        private float _currentPitch = 24f;
        private float _targetDistance = 5.4f;
        private float _currentDistance = 5.4f;

        private bool _isDraggingOrbit;
        private bool _isDraggingPan;
        private CameraPreset _activePreset = CameraPreset.RobotOverview;

        public CameraPreset ActivePreset => _activePreset;
        public float CurrentDistance => _currentDistance;

        public void BindCamera(CinemachineCamera vcam, Transform robotRoot)
        {
            cinemachineCamera = vcam;
            followTarget = robotRoot;
        }

        private void Awake()
        {
            ApplyPreset(CameraPreset.RobotOverview, instant: true);
        }

        public void ApplyPreset(CameraPreset preset, bool instant = false)
        {
            _activePreset = preset;
            switch (preset)
            {
                case CameraPreset.RobotOverview:
                    // Hero 3/4 view showing Mecanum 45-deg wheels + electronics + full Attack/Defense mechanism
                    _localFocusOffset = new Vector3(0.08f, 1.38f, 0.04f);
                    _targetYaw = -36f;
                    _targetPitch = 22f;
                    _targetDistance = 5.65f;
                    break;

                case CameraPreset.TopDownEccentricCam:
                    // Directly matches user's hand-drawn diagram (未命名.png): top-down view of horizontal 40T eccentric cam, rod & spring!
                    _localFocusOffset = new Vector3(-0.08f, 1.02f, -0.14f);
                    _targetYaw = -8f;
                    _targetPitch = 74f;
                    _targetDistance = 3.55f;
                    break;

                case CameraPreset.Photo1BaffleSide:
                    // Directly matches Photo 1 (20261211_152453.jpg): looking from -Z toward +Z (firing direction goes away from camera!)
                    _localFocusOffset = new Vector3(0.14f, 1.62f, 0.0f);
                    _targetYaw = 0f;
                    _targetPitch = 14f;
                    _targetDistance = 4.55f;
                    break;

                case CameraPreset.Photo3SpringSide:
                    // Directly matches Photo 3: looking from +Z (firing exit side) at twin red beams, coil spring, spoked wheel & black rod!
                    _localFocusOffset = new Vector3(0.14f, 1.60f, 0.0f);
                    _targetYaw = 180f;
                    _targetPitch = 14f;
                    _targetDistance = 4.55f;
                    break;

                case CameraPreset.Photo2RearMotors:
                    // Directly matches Photo 2: looking from -X at vertical & horizontal TT motors, zip tie, worm gear & horizontal 40T gears!
                    _localFocusOffset = new Vector3(0.06f, 1.56f, 0.0f);
                    _targetYaw = 72f;
                    _targetPitch = 17f;
                    _targetDistance = 4.45f;
                    break;
            }

            if (instant)
            {
                _currentLocalOffset = _localFocusOffset;
                _currentYaw = _targetYaw;
                _currentPitch = _targetPitch;
                _currentDistance = _targetDistance;
                ApplyTransformToRig();
            }
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            HandlePointerInput();

            float blend = 1f - Mathf.Exp(-smoothRate * dt);
            _currentLocalOffset = Vector3.Lerp(_currentLocalOffset, _localFocusOffset, blend);
            _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, blend);
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, blend);
            _currentDistance = Mathf.Lerp(_currentDistance, _targetDistance, blend);

            ApplyTransformToRig();
        }

        private void HandlePointerInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            bool rDown = mouse.rightButton.wasPressedThisFrame;
            bool lDown = mouse.leftButton.wasPressedThisFrame;
            bool mDown = mouse.middleButton.wasPressedThisFrame;

            if (!overUi && (rDown || lDown)) _isDraggingOrbit = true;
            if (!mouse.rightButton.isPressed && !mouse.leftButton.isPressed) _isDraggingOrbit = false;

            if (!overUi && mDown) _isDraggingPan = true;
            if (!mouse.middleButton.isPressed) _isDraggingPan = false;

            Vector2 delta = mouse.delta.ReadValue();
            if (_isDraggingOrbit)
            {
                _targetYaw += delta.x * 0.28f;
                _targetPitch = Mathf.Clamp(_targetPitch - delta.y * 0.24f, minPitch, maxPitch);
            }

            if (_isDraggingPan && cinemachineCamera != null)
            {
                Transform t = cinemachineCamera.transform;
                float panScale = _currentDistance * 0.0014f;
                Vector3 worldDelta = -t.right * (delta.x * panScale) - t.up * (delta.y * panScale);
                if (followTarget != null)
                    _localFocusOffset += followTarget.InverseTransformVector(worldDelta);
                else
                    _localFocusOffset += worldDelta;

                _localFocusOffset.x = Mathf.Clamp(_localFocusOffset.x, -2.5f, 2.5f);
                _localFocusOffset.y = Mathf.Clamp(_localFocusOffset.y, 0.35f, 3.2f);
                _localFocusOffset.z = Mathf.Clamp(_localFocusOffset.z, -2.5f, 2.5f);
            }

            if (!overUi)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float step = Mathf.Sign(scrollY) * Mathf.Max(0.28f, _targetDistance * 0.12f);
                    _targetDistance = Mathf.Clamp(_targetDistance - step, minDistance, maxDistance);
                }
            }
        }

        private void ApplyTransformToRig()
        {
            Transform targetTransform = cinemachineCamera != null ? cinemachineCamera.transform : transform;
            Vector3 pivotWorld = followTarget != null
                ? followTarget.TransformPoint(_currentLocalOffset)
                : _currentLocalOffset;

            float baseRobotYaw = followTarget != null ? followTarget.eulerAngles.y : 0f;
            Quaternion orbitRot = Quaternion.Euler(_currentPitch, baseRobotYaw + _currentYaw, 0f);
            Vector3 offset = orbitRot * new Vector3(0f, 0f, -_currentDistance);
            targetTransform.position = pivotWorld + offset;
            targetTransform.LookAt(pivotWorld, Vector3.up);
        }
    }
}
