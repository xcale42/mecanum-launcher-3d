using System;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Interactive lightweight plastic target cup on the workbench range.
    /// Detects direct hits or tip-overs, scores points once per reset, and pops visual/audio feedback.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TargetCup : MonoBehaviour
    {
        [SerializeField] private int pointValue = 25;
        [SerializeField] private float tipAngleThreshold = 34f;

        public event Action<TargetCup, int, Vector3> OnCupScored;

        private Rigidbody _rb;
        private Vector3 _initialPos;
        private Quaternion _initialRot;
        private bool _scored;
        private float _lastKnockSfxTime;
        private LauncherAudio _audio;
        private LauncherVfx _vfx;

        public bool IsScored => _scored;
        public int PointValue => pointValue;

        public void Configure(int points, LauncherAudio audioCtrl, LauncherVfx vfxCtrl)
        {
            pointValue = points;
            _audio = audioCtrl;
            _vfx = vfxCtrl;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _initialPos = transform.position;
            _initialRot = transform.rotation;
        }

        public void ResetCup()
        {
            _scored = false;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(_initialPos, _initialRot);
            _rb.Sleep();
        }

        private void Update()
        {
            if (_scored) return;

            float tilt = Vector3.Angle(transform.up, Vector3.up);
            if (tilt > tipAngleThreshold || transform.position.y < _initialPos.y - 0.55f)
            {
                TriggerScored();
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (speed > 1.2f && Time.time - _lastKnockSfxTime > 0.08f)
            {
                _lastKnockSfxTime = Time.time;
                if (_audio != null)
                    _audio.PlayTargetKnock(transform.position, Mathf.Clamp01(speed / 12f));
            }

            if (!_scored && collision.gameObject.GetComponent<PingPongBall>() != null && speed > 1.8f)
            {
                TriggerScored();
            }
        }

        private void TriggerScored()
        {
            _scored = true;
            if (_vfx != null) _vfx.EmitHitConfetti(transform.position + Vector3.up * 0.28f);
            if (_audio != null) _audio.PlayScoreChime();
            OnCupScored?.Invoke(this, pointValue, transform.position + Vector3.up * 0.45f);
        }
    }
}
