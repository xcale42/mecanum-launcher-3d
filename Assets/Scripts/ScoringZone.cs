using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Tabletop bullseye scoring ring along the launch range.
    /// Flashes emissive rim and awards points when a launched ping-pong ball passes through.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ScoringZone : MonoBehaviour
    {
        [SerializeField] private int pointValue = 50;
        [SerializeField] private Renderer rimRenderer;

        public event Action<ScoringZone, int, Vector3> OnZoneScored;

        private readonly HashSet<int> _scoredBalls = new HashSet<int>();
        private MaterialPropertyBlock _mpb;
        private Coroutine _flashRoutine;
        private LauncherAudio _audio;
        private LauncherVfx _vfx;
        private Color _baseColor;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public void Configure(int points, Renderer rim, Color accentColor, LauncherAudio audioCtrl, LauncherVfx vfxCtrl)
        {
            pointValue = points;
            rimRenderer = rim;
            _baseColor = accentColor;
            _audio = audioCtrl;
            _vfx = vfxCtrl;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (_baseColor.a <= 0.01f) _baseColor = LauncherPalette.AccentAmber;
        }

        public void ResetZone()
        {
            _scoredBalls.Clear();
        }

        private void OnTriggerEnter(Collider other)
        {
            var ball = other.GetComponent<PingPongBall>();
            if (ball == null || !ball.IsLaunched) return;

            int id = ball.GetInstanceID();
            if (!_scoredBalls.Add(id)) return;

            if (_vfx != null) _vfx.EmitHitConfetti(transform.position + Vector3.up * 0.16f);
            if (_audio != null) _audio.PlayScoreChime();
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(FlashRim());

            OnZoneScored?.Invoke(this, pointValue, transform.position + Vector3.up * 0.38f);
        }

        private IEnumerator FlashRim()
        {
            if (rimRenderer == null) yield break;
            Color bright = _baseColor * 2.2f;
            yield return EaseUtility.Tween(0.45f, u =>
            {
                Color em = Color.Lerp(bright, _baseColor * 0.35f, u);
                rimRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, _baseColor);
                _mpb.SetColor(EmissionColorId, em);
                rimRenderer.SetPropertyBlock(_mpb);
            }, EaseUtility.OutCubic, unscaled: true);
        }
    }
}
