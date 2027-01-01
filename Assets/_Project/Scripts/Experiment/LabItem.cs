using UnityEngine;

namespace MRLab
{
    public sealed class LabItem : MonoBehaviour
    {
        // 标记这个物体是否为接收试剂的锥形瓶。
        public bool isVessel;
        public Reagent reagent;
        public Transform pourSpout;
        // 根据器材类型显示瓶名或试剂名称。
        public string DisplayName => isVessel ? "反应容器" : ExperimentSession.ReagentNames[(int)reagent];
        private GameObject marker;
        private Mesh ringMesh;

        public void SetSelected(bool selected)
        {
            // 锥形瓶不显示选中光环。
            if (isVessel) return;
            // 第一次选中烧杯时创建光环。
            if (selected && !marker) CreateMarker();
            // 选中状态改变时显示或隐藏光环。
            if (marker && marker.activeSelf != selected) marker.SetActive(selected);
        }

        private void CreateMarker()
        {
            // 用细管做光环，方便从侧面看清。
            const int segments = 80, sides = 8;
            const float radius = .075f, thickness = .003f;
            var points = new Vector3[segments * sides];
            var faces = new int[points.Length * 6];
            int k = 0;
            // 沿杯底绕一圈取点。
            for (int i = 0; i < segments; i++)
            {
                float angle = i * (2 * Mathf.PI / segments);
                var outward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                // 在每个位置画出细管的圆形截面。
                for (int j = 0; j < sides; j++)
                {
                    float phase = j * (2 * Mathf.PI / sides);
                    // 找出下一小块表面的四个角。
                    int a = i * sides + j;
                    int b = i * sides + (j + 1) % sides;
                    int c = (a + sides) % points.Length;
                    int d = (b + sides) % points.Length;
                    // 将光环放在略高于杯底的位置。
                    points[a] = outward * (radius + thickness * Mathf.Cos(phase))
                        + Vector3.up * (.005f + thickness * Mathf.Sin(phase));
                    // 用两个三角形连接四个角。
                    faces[k++] = a; faces[k++] = b; faces[k++] = c;
                    faces[k++] = b; faces[k++] = d; faces[k++] = c;
                }
            }
            ringMesh = new Mesh { name = "Blue focus ring", vertices = points, triangles = faces };
            // 重新计算表面朝向，方便计算光照。
            ringMesh.RecalculateNormals();
            marker = new GameObject("Beaker focus ring", typeof(MeshFilter), typeof(MeshRenderer));
            // 让光环跟随烧杯移动。
            marker.transform.SetParent(transform, false);
            marker.GetComponent<MeshFilter>().sharedMesh = ringMesh;
            var visual = marker.GetComponent<MeshRenderer>();
            // 给光环加上蓝色材质。
            visual.sharedMaterial = Resources.Load<Material>("BeakerFocusBlue");
            // 关闭光环的阴影效果。
            visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visual.receiveShadows = false;
        }

        // 烧杯停用时隐藏光环。
        private void OnDisable() => SetSelected(false);
        // 烧杯销毁时释放光环网格。
        private void OnDestroy() { if (ringMesh) Destroy(ringMesh); }
    }
}
