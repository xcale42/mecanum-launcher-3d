using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Dynamically elongates and contracts a real 3D helical extension spring mesh
    /// between two live anchor transforms (plus optional taut silver winch wire).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class DynamicCoilSpring : MonoBehaviour
    {
        [SerializeField] private Transform startAnchor;
        [SerializeField] private Transform endAnchor;
        [SerializeField] private int coils = 13;
        [SerializeField] private float coilRadius = 0.048f;
        [SerializeField] private float wireRadius = 0.0085f;

        private MeshFilter _meshFilter;
        private Mesh _runtimeMesh;
        private float _lastBuiltLength = -1f;

        public void Configure(Transform start, Transform end, int coilCount, float radius, float wire)
        {
            startAnchor = start;
            endAnchor = end;
            coils = Mathf.Max(4, coilCount);
            coilRadius = radius;
            wireRadius = wire;
            _lastBuiltLength = -1f;
            RebuildNow();
        }

        private void OnEnable()
        {
            EnsureMesh();
            RebuildNow();
        }

        private void OnDestroy()
        {
            if (_runtimeMesh != null)
            {
                if (Application.isPlaying) Destroy(_runtimeMesh);
                else DestroyImmediate(_runtimeMesh);
                _runtimeMesh = null;
            }
        }

        private void LateUpdate()
        {
            RebuildNow();
        }

        public void RebuildNow()
        {
            if (startAnchor == null || endAnchor == null) return;
            EnsureMesh();

            Vector3 p0 = startAnchor.position;
            Vector3 p1 = endAnchor.position;
            Vector3 diff = p1 - p0;
            float dist = diff.magnitude;
            if (dist < 0.02f) return;

            transform.position = p0;
            transform.rotation = Quaternion.LookRotation(diff / dist, Vector3.up);
            transform.localScale = Vector3.one;

            if (Mathf.Abs(dist - _lastBuiltLength) > 0.0015f)
            {
                _lastBuiltLength = dist;
                ProceduralMeshFactory.UpdateCoilSpringMesh(_runtimeMesh, dist, coils, coilRadius, wireRadius, 12, 6);
            }
        }

        private void EnsureMesh()
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_runtimeMesh == null)
            {
                _runtimeMesh = new Mesh { name = "DynamicCoilSpringMesh" };
                _runtimeMesh.MarkDynamic();
                _meshFilter.sharedMesh = _runtimeMesh;
            }
            else if (_meshFilter.sharedMesh != _runtimeMesh)
            {
                _meshFilter.sharedMesh = _runtimeMesh;
            }
        }
    }
}
