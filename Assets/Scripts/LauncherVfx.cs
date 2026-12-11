using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Pooled palette-tinted particle effects for muzzle launch air-puff,
    /// ping-pong bounce micro-puffs, target hit confetti bursts, and ambient sunlit workshop dust motes.
    /// Zero Instantiate/Destroy per event; uses serialized ParticleSystem material so builds never strip shaders.
    /// </summary>
    public class LauncherVfx : MonoBehaviour
    {
        [SerializeField] private Material particleMaterial;
        [SerializeField] private ParticleSystem muzzlePuffSystem;
        [SerializeField] private ParticleSystem bouncePuffSystem;
        [SerializeField] private ParticleSystem confettiSystem;
        [SerializeField] private ParticleSystem ambientMotesSystem;

        public void Configure(
            Material mat,
            ParticleSystem muzzle,
            ParticleSystem bounce,
            ParticleSystem confetti,
            ParticleSystem motes)
        {
            particleMaterial = mat;
            muzzlePuffSystem = muzzle;
            bouncePuffSystem = bounce;
            confettiSystem = confetti;
            ambientMotesSystem = motes;
        }

        public void EmitMuzzleSnap(Vector3 worldPos, Vector3 launchDir)
        {
            if (muzzlePuffSystem == null) return;
            muzzlePuffSystem.transform.position = worldPos;
            muzzlePuffSystem.transform.rotation = Quaternion.LookRotation(launchDir.normalized, Vector3.up);
            muzzlePuffSystem.Emit(14);
        }

        public void EmitBouncePuff(Vector3 worldPos)
        {
            if (bouncePuffSystem == null) return;
            bouncePuffSystem.transform.position = worldPos;
            bouncePuffSystem.Emit(6);
        }

        public void EmitHitConfetti(Vector3 worldPos)
        {
            if (confettiSystem == null) return;
            confettiSystem.transform.position = worldPos;
            confettiSystem.Emit(34);
        }

        public int ActiveParticleCount()
        {
            int count = 0;
            if (muzzlePuffSystem != null) count += muzzlePuffSystem.particleCount;
            if (bouncePuffSystem != null) count += bouncePuffSystem.particleCount;
            if (confettiSystem != null) count += confettiSystem.particleCount;
            if (ambientMotesSystem != null) count += ambientMotesSystem.particleCount;
            return count;
        }

        public static ParticleSystem BuildMuzzleSystem(Transform parent, Material mat)
        {
            var ps = CreateBaseSystem(parent, "Vfx_MuzzlePuff", mat);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            main.startColor = LauncherPalette.PuffWarm;
            main.gravityModifier = 0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.08f;

            ApplySizeAndColorFade(ps, LauncherPalette.PuffWarm, LauncherPalette.AccentAmber);
            return ps;
        }

        public static ParticleSystem BuildBounceSystem(Transform parent, Material mat)
        {
            var ps = CreateBaseSystem(parent, "Vfx_BouncePuff", mat);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
            main.startColor = LauncherPalette.PuffWarm;
            main.gravityModifier = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.05f;

            ApplySizeAndColorFade(ps, LauncherPalette.PuffWarm, LauncherPalette.MaskingTapeTan);
            return ps;
        }

        public static ParticleSystem BuildConfettiSystem(Transform parent, Material mat)
        {
            var ps = CreateBaseSystem(parent, "Vfx_HitConfetti", mat);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
            main.gravityModifier = 0.65f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;

            var colorGrad = new Gradient();
            colorGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(LauncherPalette.AccentAmber, 0f),
                    new GradientColorKey(LauncherPalette.TargetCoral, 0.5f),
                    new GradientColorKey(LauncherPalette.TargetTeal, 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(colorGrad);

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.14f;
            ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            return ps;
        }

        public static ParticleSystem BuildAmbientMotesSystem(Transform parent, Material mat)
        {
            var ps = CreateBaseSystem(parent, "Vfx_SunlitMotes", mat);
            ps.transform.localPosition = new Vector3(3.2f, 2.2f, 0f);

            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.startColor = LauncherPalette.DustMoteWarm;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 3.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9.5f, 3.4f, 4.8f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(LauncherPalette.KeyLightWarm, 0f), new GradientColorKey(LauncherPalette.KeyLightWarm, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.32f, 0.35f), new GradientAlphaKey(0.28f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            return ps;
        }

        private static ParticleSystem CreateBaseSystem(Transform parent, string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static void ApplySizeAndColorFade(ParticleSystem ps, Color startCol, Color endCol)
        {
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0.82f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }
    }
}
