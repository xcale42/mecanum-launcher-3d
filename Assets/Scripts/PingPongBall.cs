using System;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Controls a 40mm ping-pong ball launched from the mechanism:
    /// tracks horizontal travel distance along launch direction (1 Unity unit = 10 cm),
    /// plays hollow celluloid bounce SFX, emits bounce micro-puffs, and cleans up after lifetime.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    public class PingPongBall : MonoBehaviour
    {
        public event Action<PingPongBall, float> OnFirstFloorLanding;

        private Rigidbody _rb;
        private LauncherAudio _audio;
        private LauncherVfx _vfx;
        private Vector3 _launchOrigin;
        private Vector3 _launchForwardXZ;
        private bool _launched;
        private bool _recordedLanding;
        private float _launchTime;
        private float _lastBounceSoundTime;
        private float _maxLifetime = 12f;

        public bool IsLaunched => _launched;
        public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());

        public void Initialize(LauncherAudio audioCtrl, LauncherVfx vfxCtrl)
        {
            _audio = audioCtrl;
            _vfx = vfxCtrl;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
        }

        public void MarkLaunched(Vector3 muzzleWorldPos, Vector3 launchForward)
        {
            _launchOrigin = muzzleWorldPos;
            _launchForwardXZ = Vector3.ProjectOnPlane(launchForward, Vector3.up).normalized;
            if (_launchForwardXZ.sqrMagnitude < 0.01f) _launchForwardXZ = Vector3.forward;
            _launched = true;
            _recordedLanding = false;
            _launchTime = Time.time;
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
            float speed = collision.relativeVelocity.magnitude;
            if (speed < 0.6f) return;

            if (Time.time - _lastBounceSoundTime > 0.045f)
            {
                _lastBounceSoundTime = Time.time;
                float vol = Mathf.Clamp01((speed - 0.5f) / 14f);
                if (_audio != null)
                    _audio.PlayBallBounce(transform.position, vol);

                if (speed > 2.0f && _vfx != null && collision.contactCount > 0)
                {
                    ContactPoint cp = collision.GetContact(0);
                    _vfx.EmitBouncePuff(cp.point + cp.normal * 0.02f);
                }
            }

            if (!_recordedLanding && collision.gameObject.name.Contains("StudioFloor"))
            {
                _recordedLanding = true;
                Vector3 delta = Vector3.ProjectOnPlane(transform.position - _launchOrigin, Vector3.up);
                float distUnits = Mathf.Max(0f, Vector3.Dot(delta, _launchForwardXZ));
                OnFirstFloorLanding?.Invoke(this, distUnits * 10f); // 1 unit = 10 cm
            }
        }
    }
}
