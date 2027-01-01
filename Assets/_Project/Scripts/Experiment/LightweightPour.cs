using UnityEngine;

namespace MRLab
{
    // 用直线连接杯口和瓶内液面上的两个圆环。
    [DefaultExecutionOrder(200)]
    public sealed class LightweightPour : MonoBehaviour
    {
        public Material material;
        // 液柱两端各有一个圆环，每环取 8 个点。
        private const int Rings = 2, Sides = 8;
        private Mesh mesh;
        private MeshRenderer tubeRenderer;
        private MaterialPropertyBlock sourceProperties;
        private Transform spout, target;
        private float remaining, flow = 1;
        private bool explicitEndpoints;
        private Vector3 liquidStart, liquidEnd;
        public void SetLiquidEndpoints(Vector3 start, Vector3 end, float rate)
        {
            // 保存液柱的起点和终点。
            liquidStart = start; liquidEnd = end;
            // 让液柱保持到下一次流量更新。
            explicitEndpoints = true; flow = Mathf.Clamp01(rate); remaining = .1f;
            // 流量为零时隐藏液柱。
            if (tubeRenderer) tubeRenderer.enabled = rate > 0;
        }
        private readonly Vector3[] vertices = new Vector3[Rings * Sides];

        public void Begin(Transform source, Transform destination)
        {
            // 只创建一次网格，之后重复使用。
            if (!mesh)
            {
                // 用单独的子物体显示液柱，避免覆盖其他模型。
                var obj = new GameObject("Continuous liquid column", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Pour tube runtime" };
                // 告诉引擎这个网格会经常变化。
                mesh.MarkDynamic();
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                tubeRenderer = obj.GetComponent<MeshRenderer>();
                tubeRenderer.sharedMaterial = material;
                var indices = new int[(Rings - 1) * Sides * 6];
                int n = 0;
                // 用三角形连接相邻的圆环。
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
            // 让液柱颜色跟杯内液体一致，保留原材质。
            // 从杯嘴向上找到所属烧杯。
            var cup = source.GetComponentInParent<LabItem>();
            // 找到烧杯内的液体。
            var contents = cup ? cup.transform.Find("ReagentLiquid") : null;
            var liquidRenderer = contents ? contents.GetComponent<Renderer>() : null;
            if (sourceProperties == null) sourceProperties = new MaterialPropertyBlock();
            // 清除上一杯留下的颜色设置。
            sourceProperties.Clear();
            // 优先使用杯内液体的材质。
            tubeRenderer.sharedMaterial = liquidRenderer && liquidRenderer.sharedMaterial
                ? liquidRenderer.sharedMaterial : material;
            // 复制杯内液体单独设置的颜色。
            if (liquidRenderer) liquidRenderer.GetPropertyBlock(sourceProperties);
            tubeRenderer.SetPropertyBlock(sourceProperties);
            // 还没指定出液点时先用杯嘴和目标点。
            explicitEndpoints = false;
            spout = source; target = destination; remaining = 1.4f; flow = 1;
            // 显示液柱。
            tubeRenderer.enabled = true;
        }

        // 手动倾倒时根据杯内余量控制液柱。
        public void SetFlow(float remainingFraction)
        {
            // 快倒完时减小流量。
            flow = Mathf.Clamp01(remainingFraction * 5);
            // 留出时间等待下一次手部输入。
            remaining = .1f;
        }

        public void Clear()
        {
            // 结束液柱计时。
            remaining = 0;
            // 隐藏液柱。
            if (tubeRenderer) tubeRenderer.enabled = false;
        }

        private void LateUpdate()
        {
            // 超时或找不到起点和终点时停止绘制。
            if (remaining <= 0 || !spout || !target) { Clear(); return; }
            remaining -= Time.deltaTime;
            // 确定这一帧的起点和终点。
            Vector3 start = explicitEndpoints ? liquidStart : spout.position;
            Vector3 end = explicitEndpoints ? liquidEnd : target.position;
            // 流量越大，杯口处的液柱越粗。
            float radius = .0045f * Mathf.Sqrt(flow);
            for (int j = 0; j < Sides; j++)
            {
                // 在水平圆周上计算一个点相对圆心的偏移。
                float angle = j * Mathf.PI * 2 / Sides;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                // 上端圆环以杯口出液点为中心。
                vertices[j] = transform.InverseTransformPoint(start + offset);
                // 下端圆环的半径缩小到上端的七成。
                vertices[Sides + j] = transform.InverseTransformPoint(end + offset * .7f);
            }
            // 用新顶点更新液柱形状。
            mesh.vertices = vertices;
            // 更新光照所需的表面朝向和模型范围。
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        // 物体销毁时释放液柱网格。
        private void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
