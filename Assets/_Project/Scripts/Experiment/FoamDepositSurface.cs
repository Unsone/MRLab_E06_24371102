using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MRLab
{
    // 用一张高度表记录落下的泡沫。
    // 落下的泡沫保留在原处。
    // 这种方法只能为每个位置记录一个表面高度。
    public sealed class FoamDepositSurface
    {
        private const float Cell = .025f, ParcelVolume = .00020f;
        // 记录每个格子的泡沫厚度和染色情况。
        private struct Deposit { public float height; public bool dyed; }
        private readonly Dictionary<Vector2Int, Deposit> deposits = new Dictionary<Vector2Int, Deposit>();
        private readonly Dictionary<Vector2Int, int> indices = new Dictionary<Vector2Int, int>();
        private readonly HashSet<Vector2Int> tiles = new HashSet<Vector2Int>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> white = new List<int>(), colored = new List<int>();
        private readonly Mesh mesh;
        private readonly Transform owner;
        private readonly List<Vector2Int> footprint = new List<Vector2Int>();
        private readonly List<float> weights = new List<float>();
        // 标记表面是否需要更新。
        private bool dirty;
        public int DepositCount { get; private set; }
        public int OutsideTrayCount { get; private set; }
        public int FloorCount { get; private set; }
        public float HighestSurface { get; private set; }
        public int VertexCount => mesh.vertexCount;

        public FoamDepositSurface(Transform parent, Material whiteMaterial, Material dyedMaterial)
        {
            owner = parent;
            // 用一个物体显示所有堆积的泡沫。
            var go = new GameObject("MergedFoamDeposit", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            mesh = new Mesh { name = "MergedFoamDeposit_Runtime", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            // 分别设置白色泡沫和有色泡沫的材质。
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { whiteMaterial, dyedMaterial };
        }

        // 在世界坐标系中判断落点。
        // 桌边以外的泡沫会继续落到地面。
        public float Ground(float x, float z)
        {
            // 将落点转成世界坐标。
            Vector3 world = owner.TransformPoint(new Vector3(x, 0, z));
            float y = -.01f; // 地面的高度。
            // 落点在桌面范围内时使用桌面高度。
            if (Mathf.Abs(world.x) <= 1.15f && Mathf.Abs(world.z) <= .525f) y = .89f;
            // 将高度转回泡沫的局部坐标。
            return owner.InverseTransformPoint(new Vector3(world.x, y, world.z)).y;
        }

        public float Sample(float x, float z)
        {
            // 找到落点所在的格子。
            float gx = x / Cell, gz = z / Cell;
            int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
            // 用四个角的厚度插值估算当前位置的泡沫厚度。
            float h = Mathf.Lerp(
                Mathf.Lerp(Height(new Vector2Int(ix, iz)), Height(new Vector2Int(ix+1, iz)), gx-ix),
                Mathf.Lerp(Height(new Vector2Int(ix, iz+1)), Height(new Vector2Int(ix+1, iz+1)), gx-ix), gz-iz);
            // 用支撑面高度加上泡沫厚度得到表面高度。
            return Ground(x,z) + h;
        }

        public void Add(Vector3 point, bool dyed)
        {
            footprint.Clear(); weights.Clear();
            // 找到离落点最近的网格点。
            Vector2Int center = new Vector2Int(Mathf.RoundToInt(point.x/Cell), Mathf.RoundToInt(point.z/Cell));
            float baseY = Ground(point.x, point.z), total = 0;
            // 只让新落下的泡沫向四周铺开。
            float spread = Mathf.Lerp(.17f,.32f,Mathf.Clamp01((Sample(point.x,point.z)-baseY)/.35f));
            // 计算新泡沫能铺到多少格以外。
            int reach = Mathf.CeilToInt(spread / Cell);
            for (int x = -reach; x <= reach; x++) for (int z = -reach; z <= reach; z++)
            {
                var key = center + new Vector2Int(x,z);
                Vector2 pos = new Vector2(key.x*Cell, key.y*Cell);
                float sqr = (pos - new Vector2(point.x,point.z)).sqrMagnitude / (spread*spread);
                // 跳过太远或不在同一高度的区域。
                if (sqr >= 1 || Mathf.Abs(Ground(pos.x,pos.y)-baseY) > .1f) continue;
                // 避开锥形瓶内部，防止泡沫穿过玻璃。
                if (pos.sqrMagnitude < .10f*.10f) continue;
                // 离落点越近、堆积越低的格子分到的泡沫越多。
                float weight = Mathf.Pow(1-sqr, 2) / Mathf.Pow(1+Height(key)/.06f, 3);
                footprint.Add(key); weights.Add(weight); total += weight;
            }
            // 没有可用落点时结束本次堆积。
            if (total <= 0) return;
            for (int i = 0; i < footprint.Count; i++)
            {
                var key = footprint[i];
                deposits.TryGetValue(key, out var deposit);
                // 用每格分到的体积除以底面积，得到新增厚度。
                deposit.height += ParcelVolume * weights[i] / (total * Cell * Cell);
                // 有色泡沫只改变落点附近的颜色。
                if (weights[i]/total > .002f) deposit.dyed = dyed;
                deposits[key] = deposit;
                // 记录泡沫堆的最高处。
                HighestSurface = Mathf.Max(HighestSurface, Ground(key.x*Cell,key.y*Cell)+deposit.height);
            }
            DepositCount++;
            Vector3 world = owner.TransformPoint(point);
            // 统计落在原托盘范围外的次数，供测试使用。
            if (Mathf.Abs(world.x) > .41f || Mathf.Abs(world.z-.10f) > .39f) OutsideTrayCount++;
            // 统计落到地面的次数。
            if (baseY < -.5f) FloorCount++;
            // 标记网格需要更新。
            dirty = true;
        }

        // 没有泡沫时厚度取零。
        private float Height(Vector2Int key) => deposits.TryGetValue(key, out var value) ? value.height : 0;

        public void RebuildIfDirty()
        {
            // 没有新泡沫时跳过重建。
            if (!dirty) return;
            dirty = false;
            // 清除上次的网格数据。
            vertices.Clear(); uvs.Clear(); white.Clear(); colored.Clear(); indices.Clear(); tiles.Clear();
            // 找到各个堆积点周围的小方格。
            foreach (var pair in deposits)
                for (int x=-1; x<=0; x++) for (int z=-1; z<=0; z++) tiles.Add(pair.Key + new Vector2Int(x,z));
            foreach (var tile in tiles)
            {
                var b = tile + Vector2Int.right;
                var c = tile + Vector2Int.up;
                var d = b + Vector2Int.up;
                // 避免把桌面和地面上的泡沫连成一片。
                float ground = Ground(tile.x*Cell,tile.y*Cell);
                if (Mathf.Abs(Ground(d.x*Cell,d.y*Cell)-ground) > .1f ||
                    Mathf.Abs(Ground(b.x*Cell,b.y*Cell)-ground) > .1f ||
                    Mathf.Abs(Ground(c.x*Cell,c.y*Cell)-ground) > .1f) continue;
                // 获取方格的四个顶点。
                int aIndex = Vertex(tile), bIndex = Vertex(b), cIndex = Vertex(c), dIndex = Vertex(d);
                deposits.TryGetValue(tile, out var color);
                // 根据染色情况选择材质对应的三角形列表。
                var triangles = color.dyed ? colored : white;
                // 用两个三角形铺满方格。
                triangles.Add(aIndex); triangles.Add(cIndex); triangles.Add(bIndex);
                triangles.Add(bIndex); triangles.Add(cIndex); triangles.Add(dIndex);
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetUVs(0,uvs);
            // 将两种颜色的泡沫分开绘制。
            mesh.subMeshCount=2; mesh.SetTriangles(white,0); mesh.SetTriangles(colored,1);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        }

        private int Vertex(Vector2Int key)
        {
            // 相邻方格共用的顶点只创建一次。
            if (indices.TryGetValue(key, out int index)) return index;
            index = vertices.Count; indices.Add(key,index);
            // 将顶点放在泡沫表面稍高一点的位置。
            vertices.Add(new Vector3(key.x*Cell, Ground(key.x*Cell,key.y*Cell)+Height(key)+.001f, key.y*Cell));
            // 按网格位置设置贴图坐标。
            uvs.Add(new Vector2(key.x*Cell*3,key.y*Cell*3));
            return index;
        }

        public void Reset()
        {
            // 清空堆积数据和泡沫模型。
            deposits.Clear(); mesh.Clear(); dirty=false;
            // 重置测试统计值。
            DepositCount=OutsideTrayCount=FloorCount=0; HighestSurface=0;
        }

        // 不再使用时释放网格。
        public void Dispose() { if (mesh) Object.Destroy(mesh); }
    }
}
