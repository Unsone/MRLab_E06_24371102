using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // Clip a closed cup-shaped volume by a world-horizontal plane, then cap it.
    // Volume quantiles keep tilted contents at approximately the same volume.
    [RequireComponent(typeof(MeshFilter))]
    [DefaultExecutionOrder(200)]
    public sealed class LiquidSurfaceMotion : MonoBehaviour
    {
        private Mesh mesh;
        private Vector3[] container;
        private int[] triangles;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> indices = new List<int>();
        private readonly List<Vector3> cuts = new List<Vector3>();
        private readonly List<Vector3> samples = new List<Vector3>();
        private readonly Vector3[] polygon = new Vector3[4];
        private readonly Vector3[] face = new Vector3[3];
        private float[] heights;
        private float fill = 1;
        private float lastFill = -1;
        private Vector3 lastNormal;
        private float Capacity = 1.7f;
        private Bounds sourceBounds;
        public bool Ready => mesh;
        private Vector3 GravityNormal => transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).normalized;
        public Vector3 OutletPosition
        {
            get
            {
                Vector3 n = GravityNormal;
                float ax = n.x * sourceBounds.extents.x, az = n.z * sourceBounds.extents.z;
                float length = Mathf.Sqrt(ax * ax + az * az);
                Vector3 rim = sourceBounds.center;
                rim.y = sourceBounds.min.y + sourceBounds.size.y * Capacity;
                if (length > .00001f)
                {
                    rim.x -= sourceBounds.extents.x * ax / length;
                    rim.z -= sourceBounds.extents.z * az / length;
                }
                return transform.TransformPoint(rim);
            }
        }

        private float SurfacePlane(Vector3 normal)
        {
            for (int i = 0; i < heights.Length; i++) heights[i] = Vector3.Dot(normal, samples[i]);
            System.Array.Sort(heights);
            float index = fill / Capacity * (heights.Length - 1);
            int lower = Mathf.FloorToInt(index);
            return Mathf.Lerp(heights[lower], heights[Mathf.Min(lower + 1, heights.Length - 1)], index - lower);
        }

        public float OutflowRate()
        {
            if (!Ready || fill <= .0001f) return 0;
            Vector3 n = GravityNormal;
            float plane = SurfacePlane(n);
            float rim = Vector3.Dot(n, transform.InverseTransformPoint(OutletPosition));
            float scale = transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).magnitude;
            float head = (plane - rim) * scale;
            return head > .0002f ? Mathf.Clamp01(Mathf.Sqrt(head / .015f)) : 0;
        }

        public void SetFillFraction(float fraction) { fill = Mathf.Clamp01(fraction); }

        private void Start()
        {
            var filter = GetComponent<MeshFilter>();
            var source = filter.sharedMesh;
            container = source.vertices;
            triangles = source.triangles;
            var bounds = source.bounds;
            sourceBounds = bounds;
            var cup = GetComponentInParent<LabItem>();
            if (cup && cup.pourSpout)
            {
                float rimY = transform.InverseTransformPoint(cup.pourSpout.position).y;
                Capacity = Mathf.Max(1, (rimY - bounds.min.y) / bounds.size.y);
            }
            for (int i = 0; i < container.Length; i++)
                container[i].y = bounds.min.y + (container[i].y - bounds.min.y) * Capacity;
            // Uniform deterministic cylinder volume samples; no per-frame random jitter.
            for (int y = 0; y < 16; y++)
            for (int r = 0; r < 8; r++)
            for (int a = 0; a < 16; a++)
            {
                float angle = (a + .5f) * Mathf.PI / 8;
                float radius = Mathf.Sqrt((r + .5f) / 8);
                samples.Add(new Vector3(bounds.center.x + Mathf.Cos(angle) * radius * bounds.extents.x,
                    bounds.min.y + (y + .5f) / 16 * bounds.size.y * Capacity,
                    bounds.center.z + Mathf.Sin(angle) * radius * bounds.extents.z));
            }
            heights = new float[samples.Count];
            mesh = new Mesh { name = "Gravity aligned cup liquid" };
            mesh.MarkDynamic(); filter.sharedMesh = mesh;
        }

        private void LateUpdate()
        {
            if (!mesh) return;
            Vector3 normal = transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).normalized;
            if (Mathf.Abs(fill - lastFill) < .00001f && (normal - lastNormal).sqrMagnitude < .000001f) return;
            lastFill = fill; lastNormal = normal;
            mesh.Clear();
            if (fill <= .0001f) return;
            float plane = SurfacePlane(normal);
            vertices.Clear(); indices.Clear(); cuts.Clear();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                for (int k = 0; k < 3; k++) face[k] = container[triangles[i + k]];
                int count = 0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = face[k], b = face[(k + 1) % 3];
                    float da = Vector3.Dot(normal, a) - plane, db = Vector3.Dot(normal, b) - plane;
                    if (da <= 0) polygon[count++] = a;
                    if ((da <= 0) != (db <= 0))
                    {
                        Vector3 point = Vector3.Lerp(a, b, da / (da - db));
                        polygon[count++] = point;
                        if (!cuts.Exists(p => (p - point).sqrMagnitude < .00000001f)) cuts.Add(point);
                    }
                }
                for (int k = 1; k + 1 < count; k++) AddTriangle(polygon[0], polygon[k], polygon[k + 1]);
            }
            if (cuts.Count >= 3)
            {
                Vector3 center = Vector3.zero;
                foreach (var point in cuts) center += point;
                center /= cuts.Count;
                Vector3 axis = Vector3.Cross(normal, Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
                Vector3 other = Vector3.Cross(normal, axis);
                cuts.Sort((a, b) => Mathf.Atan2(Vector3.Dot(a - center, other), Vector3.Dot(a - center, axis))
                    .CompareTo(Mathf.Atan2(Vector3.Dot(b - center, other), Vector3.Dot(b - center, axis))));
                for (int k = 0; k < cuts.Count; k++) AddTriangle(center, cuts[k], cuts[(k + 1) % cuts.Count]);
            }
            mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
        }

        private void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
