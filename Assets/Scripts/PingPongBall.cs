using System;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Realistic 40mm celluloid ping-pong ball physics (1 Unity unit = 10 cm):
    /// - Quadratic aerodynamic drag & Magnus topspin curve in FixedUpdate
    /// - Clean exit grace window so the ball clears the circular cradle socket smoothly
    /// - Real collision response with arena floor, rails, robot shield, and other ping-pong balls
    /// - Tracks horizontal launch range & plays hollow bounce SFX
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    public class PingPongBall : MonoBehaviour
    {
        public event Action<PingPongBall, float> OnFirstFloorLanding;

        private Rigidbody _rb;
        private SphereCollider _col;
        private LauncherAudio _audio;
        private Vector3 _launchOrigin;
        private Vector3 _launchForwardXZ;
        private bool _launched;
        private bool _recordedLanding;
        private int _floorBounceCount;
        private float _launchTime;
        private float _lastBounceSoundTime;
        private float _maxLifetime = 14f;
        private Collider[] _ignoredLaunchColliders;
        private bool _reEnabledLaunchColliders;

        // Realistic celluloid ping-pong ball aero constants (Physics.gravity = -45 set by LauncherGameManager)
        private const float QuadraticDragCoeff = 0.0115f;
        private const float MagnusLiftCoeff = 0.0012f;

        public bool IsLaunched => _launched;
        public bool HasLanded => _recordedLanding;
        public int FloorBounceCount => _floorBounceCount;
        public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());
        public SphereCollider SphereCol => _col != null ? _col : (_col = GetComponent<SphereCollider>());

        public void Initialize(LauncherAudio audioCtrl)
        {
            _audio = audioCtrl;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_col == null) _col = GetComponent<SphereCollider>();
        }

        public void MarkLaunched(Vector3 muzzleWorldPos, Vector3 launchForward, Collider[] exitIgnoreColliders = null)
        {
            _launchOrigin = muzzleWorldPos;
            _launchForwardXZ = Vector3.ProjectOnPlane(launchForward, Vector3.up).normalized;
            if (_launchForwardXZ.sqrMagnitude < 0.01f) _launchForwardXZ = Vector3.forward;
            _launched = true;
            _recordedLanding = false;
            _floorBounceCount = 0;
            _launchTime = Time.time;
            _reEnabledLaunchColliders = false;
            _ignoredLaunchColliders = exitIgnoreColliders;

            if (_ignoredLaunchColliders != null && SphereCol != null)
            {
                for (int i = 0; i < _ignoredLaunchColliders.Length; i++)
                {
                    if (_ignoredLaunchColliders[i] != null)
                        Physics.IgnoreCollision(SphereCol, _ignoredLaunchColliders[i], true);
                }
            }
        }

        private void FixedUpdate()
        {
            if (!_launched || _rb == null || _rb.isKinematic) return;

            // Re-enable collision with robot/cradle once ball clears the muzzle (after 0.09s)
            if (!_reEnabledLaunchColliders && _ignoredLaunchColliders != null && Time.time - _launchTime > 0.09f)
            {
                _reEnabledLaunchColliders = true;
                if (SphereCol != null)
                {
                    for (int i = 0; i < _ignoredLaunchColliders.Length; i++)
                    {
                        if (_ignoredLaunchColliders[i] != null)
                            Physics.IgnoreCollision(SphereCol, _ignoredLaunchColliders[i], false);
                    }
                }
            }

            Vector3 v = _rb.linearVelocity;
            float speed = v.magnitude;
            if (speed > 0.05f)
            {
                // Quadratic air drag F_d ~ -k * |v| * v
                _rb.AddForce(-v * (speed * QuadraticDragCoeff), ForceMode.Acceleration);

                // Magnus effect F_m ~ c * (omega x v)
                Vector3 w = _rb.angularVelocity;
                if (w.sqrMagnitude > 0.1f)
                    _rb.AddForce(Vector3.Cross(w, v) * MagnusLiftCoeff, ForceMode.Acceleration);

                // Gentle rolling deceleration once the ball has landed and is near the floor
                if (_recordedLanding && transform.position.y <= 0.26f)
                {
                    Vector3 horizVel = new Vector3(v.x, 0f, v.z);
                    _rb.AddForce(-horizVel * 1.35f, ForceMode.Acceleration);
                }
            }
        }

        private void Update()
        {
            if (!_launched) return;
            if (transform.position.y < -4f || Time.time - _launchTime > _maxLifetime)
            {
                Destroy(gameObject);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_launched) return;

            bool isFloor = collision.gameObject.name.Contains("StudioFloor");
            if (isFloor)
            {
                _floorBounceCount++;

                if (!_recordedLanding)
                {
                    _recordedLanding = true;
                    Vector3 delta = Vector3.ProjectOnPlane(transform.position - _launchOrigin, Vector3.up);
                    float distUnits = Mathf.Max(0f, Vector3.Dot(delta, _launchForwardXZ));
                    OnFirstFloorLanding?.Invoke(this, distUnits * 10f); // 1 unit = 10 cm
                }

                // Limit post-landing bounces to 2-3 clean hops then settle smoothly into rolling (no endless bouncing)
                if (_rb != null)
                {
                    Vector3 vel = _rb.linearVelocity;
                    if (_floorBounceCount == 2 && vel.y > 0f)
                    {
                        vel.y *= 0.52f;
                        vel.x *= 0.88f;
                        vel.z *= 0.88f;
                        _rb.linearVelocity = vel;
                    }
                    else if (_floorBounceCount >= 3 || (_floorBounceCount >= 2 && vel.y < 1.6f))
                    {
                        vel.y = 0f;
                        vel.x *= 0.85f;
                        vel.z *= 0.85f;
                        _rb.linearVelocity = vel;
                    }
                }
            }

            float speed = collision.relativeVelocity.magnitude;
            if (speed < 0.45f) return;

            // Spin transfer on bounce for realistic ping-pong surface friction
            if (_rb != null && collision.contactCount > 0)
            {
                Vector3 n = collision.GetContact(0).normal;
                Vector3 vTan = Vector3.ProjectOnPlane(_rb.linearVelocity, n);
                Vector3 spinAdd = Vector3.Cross(n, vTan) * 1.4f;
                _rb.angularVelocity = Vector3.Lerp(_rb.angularVelocity, spinAdd, 0.35f);
            }

            if (Time.time - _lastBounceSoundTime > 0.04f)
            {
                _lastBounceSoundTime = Time.time;
                float vol = Mathf.Clamp01((speed - 0.4f) / 13f);
                if (_audio != null)
                    _audio.PlayBallBounce(transform.position, vol);
            }
        }
    }
}
