using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Self-contained procedural PCM audio synthesizer (AudioClip.Create) with 5ms fade envelopes
    /// and master/SFX/ambient gain routing. Produces realistic TT motor whirr, spring tension creak,
    /// striker snap + steel twang, hollow ping-pong clack, target knock, triad score chime, UI click,
    /// and subtle workshop room-tone ambient bed without requiring external WAV files.
    /// </summary>
    public class LauncherAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;

        [Range(0f, 1f)] [SerializeField] private float masterVolume = 0.85f;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.90f;
        [Range(0f, 1f)] [SerializeField] private float ambientVolume = 0.45f;

        private AudioSource _ambientSource;
        private AudioSource _lowerMotorSource;
        private AudioSource _upperMotorSource;
        private AudioSource _uiSource;
        private AudioSource _worldOneShotSource;

        private AudioClip _ambientClip;
        private AudioClip _lowerMotorClip;
        private AudioClip _upperMotorClip;
        private AudioClip _strikerSnapClip;
        private AudioClip _feedClickClip;
        private AudioClip _ballBounceClip;
        private AudioClip _targetKnockClip;
        private AudioClip _scoreChimeClip;
        private AudioClip _uiClickClip;
        private AudioClip _springCreakClip;

        private float _duckMultiplier = 1f;
        private float _lowerTargetLevel;
        private float _upperTargetLevel;
        private float _lowerLevel;
        private float _upperLevel;
        private bool _initialized;

        public float MasterVolume => masterVolume;
        public float SfxVolume => sfxVolume;
        public float AmbientVolume => ambientVolume;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        public void InitializeIfNeeded()
        {
            if (_initialized) return;
            _initialized = true;

            _ambientSource      = CreateSource("AmbientBed", loop: true, spatial: false);
            _lowerMotorSource   = CreateSource("LowerMotorLoop", loop: true, spatial: false);
            _upperMotorSource   = CreateSource("UpperMotorLoop", loop: true, spatial: false);
            _uiSource           = CreateSource("UiSfx", loop: false, spatial: false);
            _worldOneShotSource = CreateSource("MechSfx", loop: false, spatial: false);

            _ambientClip     = BuildAmbientBed(4.5f);
            _lowerMotorClip  = BuildMotorLoop(1.2f, baseFreq: 118f, gearToothFreq: 42f);
            _upperMotorClip  = BuildMotorLoop(1.0f, baseFreq: 162f, gearToothFreq: 56f);
            _strikerSnapClip = BuildStrikerSnapAndTwang(0.36f);
            _feedClickClip   = BuildFeedDropClick(0.11f);
            _ballBounceClip  = BuildPingPongBounce(0.085f);
            _targetKnockClip = BuildTargetKnock(0.14f);
            _scoreChimeClip  = BuildTriadChime(0.42f);
            _uiClickClip     = BuildUiClick(0.028f);
            _springCreakClip = BuildSpringRatchet(0.075f);

            _ambientSource.clip = _ambientClip;
            _ambientSource.Play();

            _lowerMotorSource.clip = _lowerMotorClip;
            _lowerMotorSource.volume = 0f;
            _lowerMotorSource.Play();

            _upperMotorSource.clip = _upperMotorClip;
            _upperMotorSource.volume = 0f;
            _upperMotorSource.Play();

            ApplyVolumes();
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.unscaledDeltaTime;
            _lowerLevel = Mathf.MoveTowards(_lowerLevel, _lowerTargetLevel, dt * 8f);
            _upperLevel = Mathf.MoveTowards(_upperLevel, _upperTargetLevel, dt * 8f);

            float effSfx = masterVolume * sfxVolume * _duckMultiplier;
            _lowerMotorSource.volume = _lowerLevel * 0.24f * effSfx;
            _upperMotorSource.volume = _upperLevel * 0.20f * effSfx;
            _ambientSource.volume = masterVolume * ambientVolume * _duckMultiplier * 0.14f;
        }

        public void SetMasterVolume(float v)
        {
            masterVolume = Mathf.Clamp01(v);
            ApplyVolumes();
        }

        public void SetSfxVolume(float v)
        {
            sfxVolume = Mathf.Clamp01(v);
            ApplyVolumes();
        }

        public void SetAmbientVolume(float v)
        {
            ambientVolume = Mathf.Clamp01(v);
            ApplyVolumes();
        }

        public void SetPausedDuck(bool paused)
        {
            _duckMultiplier = paused ? 0.5f : 1f; // -6 dB duck while paused
            ApplyVolumes();
        }

        public void UpdateMotorLoops(float lowerNormalizedSpeed, float upperNormalizedSpeed, float timeScale)
        {
            InitializeIfNeeded();
            float ts = Mathf.Clamp(timeScale, 0.1f, 1.5f);
            _lowerTargetLevel = Mathf.Clamp01(Mathf.Abs(lowerNormalizedSpeed));
            _upperTargetLevel = Mathf.Clamp01(Mathf.Abs(upperNormalizedSpeed));
            _lowerMotorSource.pitch = Mathf.Lerp(0.55f, 1.15f, _lowerTargetLevel) * Mathf.Lerp(0.45f, 1.0f, ts);
            _upperMotorSource.pitch = Mathf.Lerp(0.60f, 1.20f, _upperTargetLevel) * Mathf.Lerp(0.45f, 1.0f, ts);
        }

        public void PlayStrikerFire(float power01)
        {
            InitializeIfNeeded();
            _worldOneShotSource.pitch = Mathf.Lerp(0.92f, 1.14f, power01) * Mathf.Lerp(0.55f, 1.0f, Time.timeScale);
            _worldOneShotSource.PlayOneShot(_strikerSnapClip, 0.85f * masterVolume * sfxVolume * _duckMultiplier);
        }

        public void PlaySpringTick(float charge01)
        {
            InitializeIfNeeded();
            _worldOneShotSource.pitch = Mathf.Lerp(0.85f, 1.45f, charge01);
            _worldOneShotSource.PlayOneShot(_springCreakClip, 0.28f * masterVolume * sfxVolume * _duckMultiplier);
        }

        public void PlayFeedDrop()
        {
            InitializeIfNeeded();
            _worldOneShotSource.pitch = Random.Range(0.94f, 1.06f);
            _worldOneShotSource.PlayOneShot(_feedClickClip, 0.58f * masterVolume * sfxVolume * _duckMultiplier);
        }

        public void PlayBallBounce(Vector3 worldPos, float intensity01)
        {
            InitializeIfNeeded();
            _worldOneShotSource.pitch = Random.Range(0.92f, 1.08f) * Mathf.Lerp(0.6f, 1.0f, Time.timeScale);
            float v = Mathf.Lerp(0.14f, 0.72f, intensity01) * masterVolume * sfxVolume * _duckMultiplier;
            _worldOneShotSource.PlayOneShot(_ballBounceClip, v);
        }

        public void PlayTargetKnock(Vector3 worldPos, float intensity01)
        {
            InitializeIfNeeded();
            _worldOneShotSource.pitch = Random.Range(0.90f, 1.10f);
            float v = Mathf.Lerp(0.25f, 0.75f, intensity01) * masterVolume * sfxVolume * _duckMultiplier;
            _worldOneShotSource.PlayOneShot(_targetKnockClip, v);
        }

        public void PlayScoreChime()
        {
            InitializeIfNeeded();
            _uiSource.pitch = Random.Range(0.97f, 1.04f);
            _uiSource.PlayOneShot(_scoreChimeClip, 0.65f * masterVolume * sfxVolume * _duckMultiplier);
        }

        public void PlayUiClick()
        {
            InitializeIfNeeded();
            _uiSource.pitch = Random.Range(0.96f, 1.05f);
            _uiSource.PlayOneShot(_uiClickClip, 0.50f * masterVolume * sfxVolume);
        }

        private void ApplyVolumes()
        {
            if (!_initialized) return;
            _ambientSource.volume = masterVolume * ambientVolume * _duckMultiplier * 0.14f;
        }

        private AudioSource CreateSource(string childName, bool loop, bool spatial)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = spatial ? 1f : 0f;
            return src;
        }

        // -------------------- Procedural PCM Synthesis --------------------

        private static AudioClip BuildAmbientBed(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random(1014);
            float brown = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = Mathf.Clamp(brown * 0.992f + white * 0.045f, -1f, 1f);
                float gentleHum = Mathf.Sin(2f * Mathf.PI * 64f * t) * 0.08f
                                + Mathf.Sin(2f * Mathf.PI * 128f * t) * 0.03f;
                // Cross-fade ends so loop is completely seamless
                float env = LoopCrossfadeEnvelope(i, n, 0.12f);
                data[i] = (brown * 0.55f + gentleHum) * env;
            }
            return MakeClip("AmbientBed", data);
        }

        private static AudioClip BuildMotorLoop(float seconds, float baseFreq, float gearToothFreq)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random((int)baseFreq * 13);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float s1 = Mathf.Sin(2f * Mathf.PI * baseFreq * t) * 0.34f;
                float s2 = Mathf.Sin(2f * Mathf.PI * baseFreq * 2f * t) * 0.20f;
                float s3 = Mathf.Sin(2f * Mathf.PI * baseFreq * 3.01f * t) * 0.12f;
                float tooth = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * gearToothFreq * t);
                float brushNoise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.86f + brushNoise * 0.14f;
                float env = LoopCrossfadeEnvelope(i, n, 0.05f);
                data[i] = ((s1 + s2 + s3) * tooth + lp * 0.22f) * env;
            }
            return MakeClip("TTMotorLoop_" + baseFreq, data);
        }

        private static AudioClip BuildStrikerSnapAndTwang(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random(2049);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Sharp plastic Technic striker slap (0..35ms)
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float slap = (noise * 0.65f + Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.45f) * Mathf.Exp(-t * 78f);
                // Metallic coil spring twang (220Hz -> 310Hz decaying over 300ms)
                float twangFreq = Mathf.Lerp(215f, 325f, Mathf.Clamp01(t * 6f));
                float twang = (Mathf.Sin(2f * Mathf.PI * twangFreq * t) * 0.42f
                             + Mathf.Sin(2f * Mathf.PI * twangFreq * 2.41f * t) * 0.20f)
                             * Mathf.Exp(-t * 11f);
                // Hollow ball pop at 15ms
                float pt = Mathf.Max(0f, t - 0.014f);
                float ballPop = t > 0.014f
                    ? Mathf.Sin(2f * Mathf.PI * 1680f * pt) * Mathf.Exp(-pt * 65f) * 0.40f
                    : 0f;
                data[i] = Mathf.Clamp((slap + twang + ballPop) * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("StrikerSnap", data);
        }

        private static AudioClip BuildPingPongBounce(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random(4040);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Characteristic hollow celluloid ping-pong resonant modes (~1450 Hz + ~2950 Hz)
                float m1 = Mathf.Sin(2f * Mathf.PI * 1460f * t) * Mathf.Exp(-t * 54f) * 0.58f;
                float m2 = Mathf.Sin(2f * Mathf.PI * 2920f * t) * Mathf.Exp(-t * 82f) * 0.34f;
                float click = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 240f) * 0.25f;
                data[i] = Mathf.Clamp((m1 + m2 + click) * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("PingPongBounce", data);
        }

        private static AudioClip BuildFeedDropClick(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float f = Mathf.Lerp(920f, 540f, t / seconds);
                float body = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 42f) * 0.55f;
                float ping = t > 0.032f
                    ? Mathf.Sin(2f * Mathf.PI * 1380f * (t - 0.032f)) * Mathf.Exp(-(t - 0.032f) * 65f) * 0.40f
                    : 0f;
                data[i] = Mathf.Clamp((body + ping) * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("FeedDropClick", data);
        }

        private static AudioClip BuildTargetKnock(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random(5512);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float thud = Mathf.Sin(2f * Mathf.PI * 340f * t) * Mathf.Exp(-t * 32f) * 0.55f;
                float hollow = Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t * 45f) * 0.30f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 120f) * 0.25f;
                data[i] = Mathf.Clamp((thud + hollow + noise) * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("TargetKnock", data);
        }

        private static AudioClip BuildTriadChime(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            float[] freqs = { 523.25f, 659.25f, 783.99f }; // C5 - E5 - G5 ascending major triad
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                for (int k = 0; k < freqs.Length; k++)
                {
                    float start = k * 0.095f;
                    if (t >= start)
                    {
                        float nt = t - start;
                        float env = Mathf.Clamp01(nt / 0.008f) * Mathf.Exp(-nt * 9.5f);
                        sum += (Mathf.Sin(2f * Mathf.PI * freqs[k] * nt) * 0.72f
                              + Mathf.Sin(2f * Mathf.PI * freqs[k] * 2f * nt) * 0.16f) * env;
                    }
                }
                data[i] = Mathf.Clamp(sum * 0.42f * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("ScoreTriad", data);
        }

        private static AudioClip BuildSpringRatchet(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float f = Mathf.Lerp(620f, 1180f, t / seconds);
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 58f) * 0.55f * FadeEnvelope(i, n);
            }
            return MakeClip("SpringRatchet", data);
        }

        private static AudioClip BuildUiClick(float seconds)
        {
            int n = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[n];
            var rng = new System.Random(909);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.65f + w * 0.35f;
                float tone = Mathf.Sin(2f * Mathf.PI * 1040f * t) * 0.35f;
                data[i] = Mathf.Clamp((lp * 0.55f + tone) * Mathf.Exp(-t * 130f) * FadeEnvelope(i, n), -1f, 1f);
            }
            return MakeClip("UiClick", data);
        }

        private static float FadeEnvelope(int sample, int totalSamples)
        {
            int fadeSamples = Mathf.Min(Mathf.RoundToInt(SampleRate * 0.005f), totalSamples / 3);
            if (fadeSamples <= 1) return 1f;
            if (sample < fadeSamples) return sample / (float)fadeSamples;
            if (sample > totalSamples - fadeSamples) return (totalSamples - sample) / (float)fadeSamples;
            return 1f;
        }

        private static float LoopCrossfadeEnvelope(int sample, int totalSamples, float frac)
        {
            int edge = Mathf.Max(1, Mathf.RoundToInt(totalSamples * frac));
            if (sample < edge) return Mathf.SmoothStep(0f, 1f, sample / (float)edge);
            if (sample > totalSamples - edge) return Mathf.SmoothStep(0f, 1f, (totalSamples - sample) / (float)edge);
            return 1f;
        }

        private static AudioClip MakeClip(string clipName, float[] samples)
        {
            var clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
