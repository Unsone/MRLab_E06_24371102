using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // 用粒子密度生成液体表面，并按容器形状处理碰撞。
    // 仿真中的世界坐标以米为单位。
    public sealed class FlipPourRuntime : MonoBehaviour
    {
        public Material material;
        public bool Running { get; private set; }
        private FlipSolver solver;
        private Transform cup, flask;
        private float cupRadius, cupHeight;
        private Mesh mesh;
        private MeshFilter filter;
        private float nextSurface;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> indices = new List<int>();
        // 记录附近网格点的液体密度。
        private readonly Dictionary<Vector3Int, float> density = new Dictionary<Vector3Int, float>();
        private readonly HashSet<Vector3Int> cells = new HashSet<Vector3Int>();
        private static readonly Vector3Int[] Corners = { new Vector3Int(0,0,0), new Vector3Int(1,0,0), new Vector3Int(1,1,0), new Vector3Int(0,1,0), new Vector3Int(0,0,1), new Vector3Int(1,0,1), new Vector3Int(1,1,1), new Vector3Int(0,1,1) };
        // 将每个立方体分成六个四面体。
        private static readonly int[,] Tets = { {0,5,1,6}, {0,1,2,6}, {0,2,3,6}, {0,3,7,6}, {0,7,4,6}, {0,4,5,6} };
        private readonly Vector3[] points = new Vector3[8];
        private readonly float[] values = new float[8];
        private readonly Vector3[] cuts = new Vector3[4];

        public void Begin(LabItem source, Transform receiver)
        {
            // 保留上次倾倒后仍在瓶内附近的粒子。
            var retained = new List<FlipSolver.Particle>();
            if (solver != null)
                foreach (var p in solver.particles)
                {
                    var local = receiver.InverseTransformPoint(p.position);
                    if (local.y >= 0 && local.y < .3f && new Vector2(local.x,local.z).magnitude < .08f) retained.Add(p);
                }
            // 开始新一轮倾倒前清除旧仿真。
            Clear();
            cup = source.transform; flask = receiver;
            // 根据杯嘴高度估算烧杯尺寸。
            cupHeight = Mathf.Max(.06f, source.pourSpout.localPosition.y);
            cupRadius = Mathf.Clamp(cupHeight * .42f, .025f, .055f);
            const float dx = .016f;
            // 将仿真网格放在烧杯和锥形瓶周围。
            Vector3 centre = (cup.position + flask.position) * .5f;
            solver = new FlipSolver(48, dx, centre - new Vector3(.384f, .18f, .384f));
            // 限制每步求解压力的次数。
            solver.pressureIterations = 25;
            // 将上次保留的粒子放回仿真中。
            solver.particles.AddRange(retained);
            // 只在开始时生成一杯有限的液体。
            float step = dx * .65f;
            // 在烧杯下半部分放置粒子。
            for (float y = .012f; y < cupHeight * .52f; y += step)
                for (float z = -cupRadius + .006f; z < cupRadius - .006f; z += step)
                    for (float x = -cupRadius + .006f; x < cupRadius - .006f; x += step)
                        // 在粒子和杯壁之间留一点空隙。
                        if (x*x + z*z < (cupRadius-.006f)*(cupRadius-.006f))
                            solver.particles.Add(new FlipSolver.Particle { position = cup.TransformPoint(new Vector3(x,y,z)) });
            // 创建显示液体表面的物体。
            var go = new GameObject("FLIP reconstructed liquid");
            go.transform.SetParent(transform, false);
            filter = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            // 允许网格使用超过 65535 个顶点。
            mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic(); filter.sharedMesh = mesh;
            Running = true;
            // 生成初始液面。
            BuildSurface();
        }

        public void Clear()
        {
            // 停止仿真。
            Running = false;
            // 删除液体物体。
            if (filter) Destroy(filter.gameObject);
            // 释放液体网格。
            if (mesh) Destroy(mesh);
            // 清空旧求解器的引用。
            solver = null;
        }

        // 脚本销毁时清理仿真资源。
        private void OnDestroy() { Clear(); }

        private System.Collections.IEnumerator Start()
        {
            // 只有启动时指定验证参数才执行自动测试。
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--flip-verify") < 0) yield break;
            Application.runInBackground = true;
            var experiment = GetComponent<ElephantToothpasteExperiment>();
            yield return null;
            // 用第二杯试剂测试倾倒。
            experiment.Select(experiment.reagents[1]); experiment.AddSelected();
            yield return new WaitForSeconds(.85f);
            // 准备保存测试结果的文件夹。
            string directory = System.IO.Path.Combine(Application.dataPath,"..","Verification");
            System.IO.Directory.CreateDirectory(directory);
            // 让相机对准瓶口附近。
            var camera = Camera.main;
            camera.transform.position = new Vector3(.25f,1.5f,-.5f);
            camera.transform.LookAt(experiment.pourTarget.position - Vector3.up*.04f);
            // 将测试画面画到临时纹理上。
            var target = new RenderTexture(1280,720,24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var capture = new Texture2D(1280,720,TextureFormat.RGB24,false);
            capture.ReadPixels(new Rect(0,0,1280,720),0,0); capture.Apply();
            // 将倾倒画面保存为图片。
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,"FLIP_Pour.png"),capture.EncodeToPNG());
            // 恢复相机原来的输出方式。
            camera.targetTexture = null; RenderTexture.active = null;
            // 释放临时图片资源。
            Destroy(target); Destroy(capture);
            yield return new WaitForSeconds(3);
            // 检查求解器是否存在且网格是否有顶点。
            bool finite = solver != null && mesh && mesh.vertexCount > 0;
            // 检查部分粒子坐标是否出现无效数值。
            if (solver != null) foreach(var p in solver.particles) finite &= !float.IsNaN(p.position.x) && !float.IsInfinity(p.position.y);
            // 保存测试结果和粒子数量。
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory,"FLIP_Result.txt"), "finite_mesh="+finite+" particles="+(solver?.particles.Count ?? 0)+" vertices="+(mesh ? mesh.vertexCount : 0));
            // 退出前测试重置功能。
            experiment.ResetExperiment();
            yield return null;
            // 检查通过且仿真已停止时返回成功。
            Application.Quit(finite && !Running ? 0 : 1);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            // 把一步分成三小步，减少粒子穿过杯壁的情况。
            for (int step = 0; step < 3; step++) solver.Step(Time.fixedDeltaTime / 3, Collide);
        }

        private void LateUpdate()
        {
            // 两次重建液面至少间隔 0.06 秒。
            if (Running && Time.time >= nextSurface) { nextSurface = Time.time + .06f; BuildSurface(); }
        }

        private void Collide(int index, Vector3 previous, Vector3 current)
        {
            var particle = solver.particles[index];
            // 检查粒子与烧杯的碰撞。
            ConstrainVessel(cup, cupRadius, cupHeight, false, previous, ref particle);
            // 检查粒子与锥形瓶的碰撞。
            ConstrainVessel(flask, .075f, .30f, true, previous, ref particle);
            float table = flask.position.y;
            // 阻止粒子落到桌面以下。
            if (particle.position.y < table + .003f) { particle.position.y = table + .003f; particle.velocity.y = Mathf.Max(0, particle.velocity.y); }
            solver.particles[index] = particle;
        }

        private static void ConstrainVessel(Transform vessel, float radius, float height, bool tapered,
            Vector3 previous, ref FlipSolver.Particle particle)
        {
            // 将移动前后的位置转到容器局部坐标系。
            Vector3 old = vessel.InverseTransformPoint(previous);
            Vector3 p = vessel.InverseTransformPoint(particle.position);
            // 越靠近瓶口，瓶身半径越小。
            float r = tapered ? Mathf.Lerp(radius, .021f, Mathf.Clamp01((p.y-.04f)/(height-.10f))) : radius;
            // 只限制从容器内部穿墙的粒子，保留开口。
            float oldR = tapered ? Mathf.Lerp(radius, .021f, Mathf.Clamp01((old.y-.04f)/(height-.10f))) : radius;
            // 跳过原本就在容器外的粒子。
            if (old.y > height || old.y < 0 || new Vector2(old.x, old.z).magnitude > oldR + .008f) return;
            // 允许粒子从杯口流出。
            if (p.y > height) return;
            Vector3 v = vessel.InverseTransformDirection(particle.velocity);
            // 阻止粒子穿过容器底部。
            if (p.y < .006f) { p.y = .006f; v.y = Mathf.Max(0, v.y); }
            float radial = new Vector2(p.x,p.z).magnitude;
            if (radial > r - .003f)
            {
                Vector3 normal = new Vector3(p.x,0,p.z).normalized;
                // 将穿过侧壁的粒子移回内侧。
                p.x = normal.x * (r-.003f); p.z = normal.z * (r-.003f);
                // 去掉速度中朝向容器外的分量。
                v -= normal * Mathf.Max(0, Vector3.Dot(v,normal));
            }
            // 将修正结果转回世界坐标。
            particle.position = vessel.TransformPoint(p);
            particle.velocity = vessel.TransformDirection(v);
        }

        private void BuildSurface()
        {
            const float h = .008f;
            // 清空上一次的液面数据。
            density.Clear(); cells.Clear(); vertices.Clear(); indices.Clear();
            foreach (var particle in solver.particles)
            {
                // 找到粒子所在的格子。
                Vector3 q = particle.position / h;
                var c = new Vector3Int(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y), Mathf.FloorToInt(q.z));
                // 遍历粒子附近的网格点。
                for (int z=-1; z<=2; z++) for (int y=-1; y<=2; y++) for (int x=-1; x<=2; x++)
                {
                    var node = c + new Vector3Int(x,y,z);
                    float d = ((Vector3)node-q).sqrMagnitude;
                    if (d >= 2.25f) continue;
                    density.TryGetValue(node, out float value);
                    // 离粒子越近，增加的密度越大。
                    density[node] = value + Mathf.Pow(1-d/2.25f,3);
                    // 标记附近需要生成液面的格子。
                    foreach (var corner in Corners) cells.Add(node-corner);
                }
            }
            foreach (var cell in cells)
            {
                // 读取立方体八个角的密度。
                for(int i=0;i<8;i++) { var node=cell+Corners[i]; points[i]=(Vector3)node*h; density.TryGetValue(node,out values[i]); }
                // 逐个处理六个四面体。
                for(int t=0;t<6;t++)
                {
                    int count=0;
                    for(int a=0;a<4;a++) for(int b=a+1;b<4;b++)
                    {
                        int ia=Tets[t,a], ib=Tets[t,b];
                        // 边的两端在液面同一侧时跳过。
                        if ((values[ia]>.45f)==(values[ib]>.45f)) continue;
                        // 找到这条边上密度达到液面门槛的位置。
                        cuts[count++]=Vector3.Lerp(points[ia],points[ib],(.45f-values[ia])/(values[ib]-values[ia]));
                    }
                    // 至少要有三个交点才能形成一个面。
                    if(count<3) continue;
                    // 将四个交点绕中心排序，组成四边形。
                    if(count==4)
                    {
                        Vector3 centre=(cuts[0]+cuts[1]+cuts[2]+cuts[3])*.25f;
                        Vector3 normal=Vector3.Cross(cuts[1]-cuts[0],cuts[2]-cuts[0]).normalized;
                        Vector3 axis=(cuts[0]-centre).normalized, side=Vector3.Cross(normal,axis);
                        System.Array.Sort(cuts,0,4,Comparer<Vector3>.Create((a,b)=>Mathf.Atan2(Vector3.Dot(a-centre,side),Vector3.Dot(a-centre,axis)).CompareTo(Mathf.Atan2(Vector3.Dot(b-centre,side),Vector3.Dot(b-centre,axis)))));
                    }
                    int first=vertices.Count;
                    // 将交点转为局部坐标后保存。
                    for(int i=0;i<count;i++) vertices.Add(transform.InverseTransformPoint(cuts[i]));
                    // 生成第一个三角形。
                    indices.Add(first);indices.Add(first+1);indices.Add(first+2);
                    // 有四个交点时再补一个三角形。
                    if(count==4){indices.Add(first);indices.Add(first+2);indices.Add(first+3);}
                }
            }
            // 用新的液体表面替换旧网格。
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
    }
}
