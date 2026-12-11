using System;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Controls a launched or chambered 40mm ping-pong ball: tracks horizontal distance from muzzle
    /// (1 Unity unit = 10 cm), plays realistic hollow bounce SFX, emits landing micro-puffs, and
    /// notifies the game manager of best landing distance.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    public class PingPongBall : MonoBehaviour
    {
        public event Action<PingPongBall, float> OnFirstTableLanding;

        private Rigidbody _rb;
        private LauncherAudio _audio;
        private LauncherVfx _vfx;
        private Vector3 _launchOrigin;
        private bool _launched;
        private bool _recordedLanding;
        private float _launchTime;
        private float _lastBounceSoundTime;
        private float _maxLifetime = 16f;

        public bool IsLaunched => _launched;
        public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());

        public void Initialize(LauncherAudio audioCtrl, LauncherVfx vfxCtrl)
        {
            _audio = audioCtrl;
            _vfx = vfxCtrl;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
        }

        public void MarkLaunched(Vector3 muzzleWorldPos)
        {
            _launchOrigin = muzzleWorldPos;
            _launched = true;
            _recordedLanding = false;
            _launchTime = Time.time;
        }

        private void Update()
        {
            if (!_launched) return;

            // Despawn balls that fall far below workbench or exceed lifetime
            if (transform.position.y < -6f || Time.time - _launchTime > _maxLifetime)
            {
                Destroy(gameObject);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_launched) return;

            float speed = collision.relativeVelocity.magnitude;
            if (speed < 0.7f) return;

            if (Time.time - _lastBounceSoundTime > 0.045f)
            {
                _lastBounceSoundTime = Time.time;
                float vol = Mathf.Clamp01((speed - 0.6f) / 14f);
                if (_audio != null)
                    _audio.PlayBallBounce(transform.position, vol);

                if (speed > 2.2f && _vfx != null && collision.contactCount > 0)
                {
                    ContactPoint cp = collision.GetContact(0);
                    _vfx.EmitBouncePuff(cp.point + cp.normal * 0.02f);
                }
            }

            if (!_recordedLanding && collision.gameObject.name.Contains("Workbench"))
            {
                _recordedLanding = true;
                float distUnits = Mathf.Max(0f, transform.position.x - _launchOrigin.x);
                float distCm = distUnits * 10f; // 1 Unity unit = 10 cm
                OnFirstTableLanding?.Invoke(this, distCm);
            }
        }
    }
}
