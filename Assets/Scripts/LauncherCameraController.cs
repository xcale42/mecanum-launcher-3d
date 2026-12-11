using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LauncherSim
{
    /// <summary>
    /// Cinemachine 3.x orbital inspection camera controller.
    /// Supports 360-degree drag orbit, scroll zoom, middle-drag / WASD pan,
    /// 5 smooth preset viewpoints matched to the 3 reference photos + Overview + Target Range,
    /// slow idle orbit during the Title screen, and Cinemachine Impulse recoil.
    /// </summary>
    public class LauncherCameraController : MonoBehaviour
    {
        [SerializeField] private CinemachineCamera cinemachineCamera;

        public enum CameraPreset
        {
            Overview = 0,
            RightGearsPhoto1 = 1,
            LeftSpringPhoto3 = 2,
            RearChutePhoto2 = 3,
            TargetRange = 4
        }

        [Header("Orbit Limits")]
        [SerializeField] private float minDistance = 1.65f;
        [SerializeField] private float maxDistance = 13.5f;
        [SerializeField] private float minPitch = 6f;
        [SerializeField] private float maxPitch = 76f;
        [SerializeField] private float smoothRate = 9f;

        private Vector3 _targetFocus = new Vector3(1.55f, 0.96f, 0f);
        private Vector3 _currentFocus = new Vector3(1.55f, 0.96f, 0f);
        private float _targetYaw = 28f;
        private float _currentYaw = 28f;
        private float _targetPitch = 20f;
        private float _currentPitch = 20f;
        private float _targetDistance = 5.3f;
        private float _currentDistance = 5.3f;

        private bool _idleOrbitMode = true;
        private bool _isDraggingOrbit;
        private bool _isDraggingPan;
        private CameraPreset _activePreset = CameraPreset.Overview;

        public CameraPreset ActivePreset => _activePreset;
        public float CurrentDistance => _currentDistance;
        public Vector3 CurrentFocus => _currentFocus;

        public void BindCamera(CinemachineCamera vcam)
        {
            cinemachineCamera = vcam;
        }

        public void SetIdleOrbit(bool idle)
        {
            _idleOrbitMode = idle;
        }

        private void Awake()
        {
            ApplyPreset(CameraPreset.Overview, instant: true);
        }

        public void ApplyPreset(CameraPreset preset, bool instant = false)
        {
            _activePreset = preset;
            switch (preset)
            {
                case CameraPreset.Overview:
                    // Hero 3/4 workshop view showing full launcher gear side + muzzle + glowing rings & target cups ahead
                    _targetFocus = new Vector3(1.60f, 0.96f, 0.0f);
                    _targetYaw = 28f;
                    _targetPitch = 20f;
                    _targetDistance = 5.35f;
                    break;

                case CameraPreset.RightGearsPhoto1:
                    // Matches Photo 1 (-Z side): blue taped baffle, worm gear, twin 40T gears, white cam gear
                    _targetFocus = new Vector3(0.18f, 1.04f, -0.04f);
                    _targetYaw = 0f;
                    _targetPitch = 10f;
                    _targetDistance = 3.50f;
                    break;

                case CameraPreset.LeftSpringPhoto3:
                    // Matches Photo 3 (+Z side): twin red Technic beams, coiled spring, spoked crank wheel & black rod
                    _targetFocus = new Vector3(0.18f, 1.04f, 0.04f);
                    _targetYaw = 180f;
                    _targetPitch = 11f;
                    _targetDistance = 3.50f;
                    break;

                case CameraPreset.RearChutePhoto2:
                    // Matches Photo 2 (Rear-3/4 from -X looking +X): vertical yellow TT motor, zip tie, worm gear, ball chute
                    _targetFocus = new Vector3(0.08f, 1.04f, 0.0f);
                    _targetYaw = 70f;
                    _targetPitch = 16f;
                    _targetDistance = 3.55f;
                    break;

                case CameraPreset.TargetRange:
                    // Wide elevated range angle watching full ballistic arc, ruler & target cups!
                    _targetFocus = new Vector3(4.1f, 0.86f, 0.0f);
                    _targetYaw = 24f;
                    _targetPitch = 24f;
                    _targetDistance = 9.6f;
                    break;
            }

            if (instant)
            {
                _currentFocus = _targetFocus;
                _currentYaw = _targetYaw;
                _currentPitch = _targetPitch;
                _currentDistance = _targetDistance;
                ApplyTransformToRig();
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            if (_idleOrbitMode)
            {
                // Title screen gentle 5 deg/s idle orbit framing centerpiece cleanly in center-right
                _targetFocus = new Vector3(0.32f, 1.04f, 0.0f);
                _targetPitch = 18f;
                _targetDistance = 4.75f;
                _targetYaw += 5.0f * dt;
            }
            else
            {
                HandlePointerAndKeyboardInput(dt);
            }

            float blend = 1f - Mathf.Exp(-smoothRate * dt);
            _currentFocus = Vector3.Lerp(_currentFocus, _targetFocus, blend);
            _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, blend);
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, blend);
            _currentDistance = Mathf.Lerp(_currentDistance, _targetDistance, blend);

            ApplyTransformToRig();
        }

        private void HandlePointerAndKeyboardInput(float dt)
        {
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (mouse != null)
            {
                bool rDown = mouse.rightButton.wasPressedThisFrame;
                bool lDown = mouse.leftButton.wasPressedThisFrame;
                bool mDown = mouse.middleButton.wasPressedThisFrame;

                if (!overUi && (rDown || lDown))
                    _isDraggingOrbit = true;
                if (!mouse.rightButton.isPressed && !mouse.leftButton.isPressed)
                    _isDraggingOrbit = false;

                if (!overUi && mDown)
                    _isDraggingPan = true;
                if (!mouse.middleButton.isPressed)
                    _isDraggingPan = false;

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
                    _targetFocus -= t.right * (delta.x * panScale);
                    _targetFocus -= t.up * (delta.y * panScale);
                    ClampFocus();
                }

                if (!overUi)
                {
                    float scrollY = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.01f)
                    {
                        float step = Mathf.Sign(scrollY) * Mathf.Max(0.32f, _targetDistance * 0.12f);
                        _targetDistance = Mathf.Clamp(_targetDistance - step, minDistance, maxDistance);
                    }
                }
            }

            // WASD / Arrow smooth pan
            if (kb != null && cinemachineCamera != null)
            {
                Vector2 move = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

                if (move.sqrMagnitude > 0.01f)
                {
                    Vector3 fwd = Vector3.ProjectOnPlane(cinemachineCamera.transform.forward, Vector3.up).normalized;
                    Vector3 right = Vector3.ProjectOnPlane(cinemachineCamera.transform.right, Vector3.up).normalized;
                    float panSpeed = Mathf.Max(2.2f, _currentDistance * 0.55f);
                    _targetFocus += (fwd * move.y + right * move.x).normalized * (panSpeed * dt);
                    ClampFocus();
                }
            }
        }

        private void ClampFocus()
        {
            _targetFocus.x = Mathf.Clamp(_targetFocus.x, -1.8f, 9.2f);
            _targetFocus.y = Mathf.Clamp(_targetFocus.y, 0.25f, 3.2f);
            _targetFocus.z = Mathf.Clamp(_targetFocus.z, -3.5f, 3.5f);
        }

        private void ApplyTransformToRig()
        {
            Transform targetTransform = cinemachineCamera != null ? cinemachineCamera.transform : transform;
            // Yaw = 0 faces +Z from -Z (matching Photo 1 directly!)
            Quaternion orbitRot = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            Vector3 offset = orbitRot * new Vector3(0f, 0f, -_currentDistance);
            targetTransform.position = _currentFocus + offset;
            targetTransform.LookAt(_currentFocus, Vector3.up);
        }
    }
}
