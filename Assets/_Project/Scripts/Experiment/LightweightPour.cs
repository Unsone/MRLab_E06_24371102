using UnityEngine;

namespace MRLab
{
    // A small continuous tube following a ballistic arc; no particle/grid solver.
    [DefaultExecutionOrder(200)]
    public sealed class LightweightPour : MonoBehaviour
    {
        public Material material;
        private const int Rings = 20, Sides = 8;
        private Mesh mesh;
        private MeshRenderer tubeRenderer;
        private MaterialPropertyBlock sourceProperties;
        private Transform spout, target;
        private float remaining, flow = 1;
        private bool explicitEndpoints;
        private Vector3 liquidStart, liquidEnd;
        public void SetLiquidEndpoints(Vector3 start, Vector3 end, float rate)
        {
            liquidStart = start; liquidEnd = end;
            explicitEndpoints = true; flow = Mathf.Clamp01(rate); remaining = .1f;
            if (tubeRenderer) tubeRenderer.enabled = rate > 0;
        }
        private readonly Vector3[] vertices = new Vector3[Rings * Sides];

        public void Begin(Transform source, Transform destination)
        {
            if (!mesh)
            {
                // Use a child so the effect never replaces an existing experiment mesh.
                var obj = new GameObject("Continuous liquid column", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Pour tube runtime" };
                mesh.MarkDynamic();
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                tubeRenderer = obj.GetComponent<MeshRenderer>();
                tubeRenderer.sharedMaterial = material;
                var indices = new int[(Rings - 1) * Sides * 6];
                int n = 0;
                for (int r = 0; r < Rings - 1; r++)
                for (int j = 0; j < Sides; j++)
                {
                    int a = r * Sides + j, b = r * Sides + (j + 1) % Sides;
                    indices[n++] = a; indices[n++] = b; indices[n++] = a + Sides;
                    indices[n++] = b; indices[n++] = b + Sides; indices[n++] = a + Sides;
                }
                mesh.vertices = vertices;
                mesh.triangles = indices;
            }
            // Match the source liquid's material and per-renderer tint without modifying shared assets.
            var cup = source.GetComponentInParent<LabItem>();
            var contents = cup ? cup.transform.Find("ReagentLiquid") : null;
            var liquidRenderer = contents ? contents.GetComponent<Renderer>() : null;
            if (sourceProperties == null) sourceProperties = new MaterialPropertyBlock();
            sourceProperties.Clear();
            tubeRenderer.sharedMaterial = liquidRenderer && liquidRenderer.sharedMaterial
                ? liquidRenderer.sharedMaterial : material;
            if (liquidRenderer) liquidRenderer.GetPropertyBlock(sourceProperties);
            tubeRenderer.SetPropertyBlock(sourceProperties);
            explicitEndpoints = false;
            spout = source; target = destination; remaining = 1.4f; flow = 1;
            tubeRenderer.enabled = true;
        }

        // VR drives the duration from remaining cup contents, including pauses.
        public void SetFlow(float remainingFraction)
        {
            flow = Mathf.Clamp01(remainingFraction * 5);
            remaining = .1f;
        }

        public void Clear()
        {
            remaining = 0;
            if (tubeRenderer) tubeRenderer.enabled = false;
        }

        private void LateUpdate()
        {
            if (remaining <= 0 || !spout || !target) { Clear(); return; }
            remaining -= Time.deltaTime;
            Vector3 start = explicitEndpoints ? liquidStart : spout.position;
            Vector3 end = explicitEndpoints ? liquidEnd : target.position;
            float travel = Mathf.Sqrt(2 * Mathf.Max(.02f, start.y - end.y) / 9.81f);
            Vector3 velocity = (end - start - .5f * Physics.gravity * travel * travel) / travel;
            for (int r = 0; r < Rings; r++)
            {
                float t = travel * r / (Rings - 1);
                Vector3 center = start + velocity * t + .5f * Physics.gravity * t * t;
                Vector3 tangent = (velocity + Physics.gravity * t).normalized;
                Vector3 axis = Vector3.Cross(tangent, Vector3.right).normalized;
                if (axis.sqrMagnitude < .1f) axis = Vector3.Cross(tangent, Vector3.forward).normalized;
                Vector3 other = Vector3.Cross(tangent, axis);
                float radius = .0045f * Mathf.Sqrt(flow) * Mathf.Lerp(1, .7f, r / (float)(Rings - 1));
                for (int j = 0; j < Sides; j++)
                {
                    float angle = j * Mathf.PI * 2 / Sides;
                    vertices[r * Sides + j] = transform.InverseTransformPoint(center + radius * (axis * Mathf.Cos(angle) + other * Mathf.Sin(angle)));
                }
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        private void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
