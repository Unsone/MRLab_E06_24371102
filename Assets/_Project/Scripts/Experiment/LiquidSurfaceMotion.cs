using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // 用水平面切开杯内模型，再封住液体顶部。
    // 根据采样点比例让烧杯倾斜前后的液体体积近似不变。
    [RequireComponent(typeof(MeshFilter))]
    [DefaultExecutionOrder(200)]
    public sealed class LiquidSurfaceMotion : MonoBehaviour
    {
        private Mesh mesh;
        private Vector3[] container;
        private int[] triangles;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> indices = new List<int>();
        // 保存液面与杯壁的交点。
        private readonly List<Vector3> cuts = new List<Vector3>();
        // 用杯内采样点估算液面高度。
        private readonly List<Vector3> samples = new List<Vector3>();
        private readonly Vector3[] polygon = new Vector3[4];
        private readonly Vector3[] face = new Vector3[3];
        private float[] heights;
        // 初始液量记为一整份。
        private float fill = 1;
        private float lastFill = -1;
        private Vector3 lastNormal;
        private float Capacity = 1.7f;
        private Bounds sourceBounds;
        public bool Ready => mesh;
        // 把世界竖直方向换算成液体局部坐标下的平面法向量。
        private Vector3 GravityNormal => transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).normalized;
        public Vector3 OutletPosition
        {
            get
            {
                Vector3 n = GravityNormal;
                // 判断烧杯向哪边倾斜。
                float ax = n.x * sourceBounds.extents.x, az = n.z * sourceBounds.extents.z;
                float length = Mathf.Sqrt(ax * ax + az * az);
                Vector3 rim = sourceBounds.center;
                // 先找到杯口中心的高度。
                rim.y = sourceBounds.min.y + sourceBounds.size.y * Capacity;
                // 烧杯倾斜时移到杯沿最低点。
                if (length > .00001f)
                {
                    rim.x -= sourceBounds.extents.x * ax / length;
                    rim.z -= sourceBounds.extents.z * az / length;
                }
                // 将出液点转成世界坐标。
                return transform.TransformPoint(rim);
            }
        }

        private float SurfacePlane(Vector3 normal)
        {
            // 沿液面法向量计算每个采样点的相对高度。
            for (int i = 0; i < heights.Length; i++) heights[i] = Vector3.Dot(normal, samples[i]);
            // 将采样点的高度从低到高排序。
            System.Array.Sort(heights);
            // 根据液体占杯子容量的比例找到对应的高度下标。
            float index = fill / Capacity * (heights.Length - 1);
            int lower = Mathf.FloorToInt(index);
            // 在相邻两个高度之间插值，让液面平滑变化。
            return Mathf.Lerp(heights[lower], heights[Mathf.Min(lower + 1, heights.Length - 1)], index - lower);
        }

        public float OutflowRate()
        {
            // 杯子已空或液面还没准备好时不出液。
            if (!Ready || fill <= .0001f) return 0;
            Vector3 n = GravityNormal;
            float plane = SurfacePlane(n);
            // 沿同一方向计算杯沿最低点的高度。
            float rim = Vector3.Dot(n, transform.InverseTransformPoint(OutletPosition));
            float scale = transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).magnitude;
            // 算出液面高出杯沿多少米。
            float head = (plane - rim) * scale;
            // 忽略极小的高度差，超过门槛后按高度差的平方根计算流量。
            return head > .0002f ? Mathf.Clamp01(Mathf.Sqrt(head / .015f)) : 0;
        }

        // 把剩余液量限制在零到一整份之间。
        public void SetFillFraction(float fraction) { fill = Mathf.Clamp01(fraction); }

        private void Start()
        {
            var filter = GetComponent<MeshFilter>();
            var source = filter.sharedMesh;
            // 复制初始模型数据，留作每次裁剪的基础。
            container = source.vertices;
            triangles = source.triangles;
            var bounds = source.bounds;
            sourceBounds = bounds;
            var cup = GetComponentInParent<LabItem>();
            if (cup && cup.pourSpout)
            {
                // 把杯嘴位置换算成液体局部坐标下的高度。
                float rimY = transform.InverseTransformPoint(cup.pourSpout.position).y;
                // 计算杯内总高度是初始液体高度的多少倍。
                Capacity = Mathf.Max(1, (rimY - bounds.min.y) / bounds.size.y);
            }
            // 将用于裁剪的模型向上拉伸到杯口。
            for (int i = 0; i < container.Length; i++)
                container[i].y = bounds.min.y + (container[i].y - bounds.min.y) * Capacity;
            // 固定采样位置，避免每帧随机取点导致液面抖动。
            for (int y = 0; y < 16; y++)
            for (int r = 0; r < 8; r++)
            for (int a = 0; a < 16; a++)
            {
                float angle = (a + .5f) * Mathf.PI / 8;
                // 对半径比例开平方，让采样点在圆面上分布更均匀。
                float radius = Mathf.Sqrt((r + .5f) / 8);
                samples.Add(new Vector3(bounds.center.x + Mathf.Cos(angle) * radius * bounds.extents.x,
                    bounds.min.y + (y + .5f) / 16 * bounds.size.y * Capacity,
                    bounds.center.z + Mathf.Sin(angle) * radius * bounds.extents.z));
            }
            heights = new float[samples.Count];
            // 为变化的液体单独创建一个网格。
            mesh = new Mesh { name = "Gravity aligned cup liquid" };
            mesh.MarkDynamic(); filter.sharedMesh = mesh;
        }

        private void LateUpdate()
        {
            if (!mesh) return;
            // 计算能让液面在世界空间保持水平的法向量。
            Vector3 normal = transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).normalized;
            // 倾斜程度和液量都没变时跳过重建。
            if (Mathf.Abs(fill - lastFill) < .00001f && (normal - lastNormal).sqrMagnitude < .000001f) return;
            lastFill = fill; lastNormal = normal;
            // 先清空旧网格，避免空杯里残留液体。
            mesh.Clear();
            if (fill <= .0001f) return;
            // 计算新的液面高度。
            float plane = SurfacePlane(normal);
            vertices.Clear(); indices.Clear(); cuts.Clear();
            // 用水平面逐个裁剪三角形。
            for (int i = 0; i < triangles.Length; i += 3)
            {
                for (int k = 0; k < 3; k++) face[k] = container[triangles[i + k]];
                int count = 0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = face[k], b = face[(k + 1) % 3];
                    // 判断这条边的两个端点分别在液面的哪一侧。
                    float da = Vector3.Dot(normal, a) - plane, db = Vector3.Dot(normal, b) - plane;
                    // 保留液面上或液面以下的顶点。
                    if (da <= 0) polygon[count++] = a;
                    if ((da <= 0) != (db <= 0))
                    {
                        // 计算这条边与液面的交点。
                        Vector3 point = Vector3.Lerp(a, b, da / (da - db));
                        polygon[count++] = point;
                        // 相同的交点只保存一次。
                        if (!cuts.Exists(p => (p - point).sqrMagnitude < .00000001f)) cuts.Add(point);
                    }
                }
                // 将液面以下的部分重新拆成三角形。
                for (int k = 1; k + 1 < count; k++) AddTriangle(polygon[0], polygon[k], polygon[k + 1]);
            }
            if (cuts.Count >= 3)
            {
                // 求所有交点的中心。
                Vector3 center = Vector3.zero;
                foreach (var point in cuts) center += point;
                center /= cuts.Count;
                // 在液面上找两条互相垂直的方向作为坐标轴。
                Vector3 axis = Vector3.Cross(normal, Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
                Vector3 other = Vector3.Cross(normal, axis);
                // 按绕中心的角度排列交点。
                cuts.Sort((a, b) => Mathf.Atan2(Vector3.Dot(a - center, other), Vector3.Dot(a - center, axis))
                    .CompareTo(Mathf.Atan2(Vector3.Dot(b - center, other), Vector3.Dot(b - center, axis))));
                // 连接中心和相邻交点，用一圈三角形封住液面。
                for (int k = 0; k < cuts.Count; k++) AddTriangle(center, cuts[k], cuts[(k + 1) % cuts.Count]);
            }
            // 将裁剪后的形状写入液体网格。
            mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count;
            // 保存这个三角形的三个顶点。
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            // 按相同顺序记录三个顶点的编号。
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
        }

        // 物体销毁时释放液体网格。
        private void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
