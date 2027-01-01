using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MRLab
{
    // 用固定的密度值找出整条泡沫的表面。
    // 接触时只调整附近的泡沫，避免整堆一起膨胀。
    public sealed partial class FoamVolumeSurface : IDisposable
    {
        public const float Cell = .027f;
        private readonly Mesh mesh;
        private readonly Transform owner;
        // 保存各网格点的泡沫密度和染色量。
        private float[] field = new float[0], dye = new float[0];
        // 暂存各格的变化量，等这一轮算完再统一更新。
        private float[] flux=new float[0],dyeFlux=new float[0];
        // 标记泡沫不能进入的区域。
        private bool[] solid=new bool[0];
        private Vector3 min;
        private int nx,ny,nz,size;
        // 用这个密度值区分泡沫内外。
        private const float iso=.33f;
        // 一个采样点同时保存位置、泡沫量、影响半径和染色标记。
        private readonly List<(Vector3 point, float mass, float radius, bool colored)> samples = new();
        private static readonly Vector3Int[] BoundaryDirections = {
            Vector3Int.left, Vector3Int.right, Vector3Int.down, Vector3Int.up,
            new Vector3Int(0, 0, -1), new Vector3Int(0, 0, 1)
        };

        public FoamVolumeSurface(Transform parent,MeshFilter filter)
        {
            owner=parent;
            // 为不断变化的泡沫表面创建网格。
            mesh=new Mesh {name="ConservedFoamVolume_Runtime",indexFormat=IndexFormat.UInt32};
            mesh.MarkDynamic(); filter.sharedMesh=mesh;
        }
        public BoxCollider SupportTable { get; set; }
        public float Ground(float x,float z)
        {
            // 在世界坐标系中检查支撑面的位置。
            Vector3 world=owner.TransformPoint(new Vector3(x,0,z));
            float height = -.01f;
            if (SupportTable)
            {
                var bounds = SupportTable.bounds;
                if (world.x >= bounds.min.x && world.x <= bounds.max.x &&
                    world.z >= bounds.min.z && world.z <= bounds.max.z)
                    height = bounds.max.y;
            }
            // 未配置碰撞体时沿用原来的桌面范围。
            else if (Mathf.Abs(world.x) <= 1.15f && Mathf.Abs(world.z) <= .525f)
                height = .89f;

            world.y = height;
            return owner.InverseTransformPoint(world).y;
        }

        // 三角形生成见 FoamSurfaceMesh，测试统计见 FoamMeasurements。
        public void Rebuild(List<Vector3> points, List<float> volumes, List<bool> colors,
            float totalVolume, Vector3? outlet = null)
        {
            // 没有泡沫时清空旧表面。
            if (points.Count == 0 || totalVolume <= 0) { Reset(); return; }

            // 沿泡沫柱补点。
            BuildSamples(points, volumes, colors, outlet);
            // 根据采样点生成三维密度场。
            BuildDensityGrid(points[0]);
            // 标记桌面以下和瓶身内部的网格点。
            MarkSolids();
            // 将落进障碍物的泡沫移到外面。
            ResolveSolidBoundary();
            // 让过于密集的泡沫向周围散开。
            RelaxDensity();
            // 从密度场提取三角形表面。
            MeshVolume = Extract();
            // 比较网格体积和预期体积。
            RelativeVolumeError = Mathf.Abs(MeshVolume - totalVolume) / totalVolume;

            UpdateMesh();
            MeasureThickness();
            MeasureConnectivity();
        }

        private void UpdateMesh()
        {
            // 将新表面的顶点写入网格。
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            // 分别绘制白色和有色的三角形。
            mesh.subMeshCount = 2;
            mesh.SetTriangles(white, 0);
            mesh.SetTriangles(colored, 1);
            // 更新贴图方向和模型范围。
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        private void BuildSamples(List<Vector3> points, List<float> volumes, List<bool> colors, Vector3? outlet)
        {
            samples.Clear();
            for(int i=0;i<points.Count;i++)
            {
                // 取当前点和前一点的中点作为这一段的起点。
                Vector3 a=i>0?(points[i-1]+points[i])*.5f:points[i];
                // 仍在喷发时将最后一段连到瓶口。
                Vector3 b=i<points.Count-1?(points[i]+points[i+1])*.5f:outlet??points[i];
                float first=Vector3.Distance(a,points[i]),second=Vector3.Distance(points[i],b),length=first+second;
                // 根据这段泡沫的体积和长度估算粗细。
                // 同样多的泡沫拉长会变细，压短会变粗。
                float radius=Mathf.Clamp(2*Mathf.Sqrt(volumes[i]/(Mathf.PI*Mathf.Max(.012f,length))),.045f,.18f);
                // 长度接近零时只保留一个采样点。
                if(length<.00001f) samples.Add((points[i], volumes[i], radius, colors[i]));
                else
                {
                    // 按两侧长度的比例分配这段泡沫。
                    AddSpan(a,points[i],volumes[i]*first/length,radius,colors[i]);
                    AddSpan(points[i],b,volumes[i]*second/length,radius,colors[i]);
                }
            }
        }

        private void BuildDensityGrid(Vector3 firstPoint)
        {
            // 找出能够包住所有泡沫的范围。
            Vector3 low = firstPoint, high = firstPoint;
            float margin=.05f;
            foreach (var sample in samples)
            {
                low=Vector3.Min(low,sample.point); high=Vector3.Max(high,sample.point);
                // 在最粗的泡沫周围留出计算空间。
                margin=Mathf.Max(margin,sample.radius+Cell*2);
            }
            // 将范围的起点对齐网格。
            min = new Vector3(
                Mathf.Floor((low.x - margin) / Cell) * Cell,
                Mathf.Floor((low.y - margin) / Cell) * Cell,
                Mathf.Floor((low.z - margin) / Cell) * Cell);
            high+=Vector3.one*margin;
            // 计算三个方向各需要多少个网格点。
            nx = Mathf.CeilToInt((high.x - min.x) / Cell) + 1;
            ny = Mathf.CeilToInt((high.y - min.y) / Cell) + 1;
            nz = Mathf.CeilToInt((high.z - min.z) / Cell) + 1;
            size=nx*ny*nz;
            // 原数组放不下时才扩大容量。
            if (field.Length < size)
            {
                field = new float[size];
                dye = new float[size];
                flux = new float[size];
                dyeFlux = new float[size];
                solid = new bool[size];
            }
            else { Array.Clear(field,0,size); Array.Clear(dye,0,size);Array.Clear(solid,0,size); }
            // 把每个采样点的泡沫分到附近的网格点上。
            foreach (var sample in samples)
            {
                float radius=sample.radius,square=radius*radius;
                float density=sample.mass*1.56668147f/(radius*radius*radius);
                Vector3 grid=(sample.point-min)/Cell;
                int reach = Mathf.CeilToInt(radius / Cell);
                int cx = Mathf.RoundToInt(grid.x);
                int cy = Mathf.RoundToInt(grid.y);
                int cz = Mathf.RoundToInt(grid.z);
                for(int z=Mathf.Max(0,cz-reach);z<=Mathf.Min(nz-1,cz+reach);z++)
                for(int y=Mathf.Max(0,cy-reach);y<=Mathf.Min(ny-1,cy+reach);y++)
                for(int x=Mathf.Max(0,cx-reach);x<=Mathf.Min(nx-1,cx+reach);x++)
                {
                    // 离采样中心越远，分到的权重越小。
                    float q=1-(new Vector3(x,y,z)-grid).sqrMagnitude*Cell*Cell/square;
                    if(q<=0) continue;
                    int index=Index(x, y, z); float value=density*q*q*q;
                    // 把当前采样点的贡献累加到密度场。
                    field[index]+=value; if(sample.colored) dye[index]+=value;
                }
            }
        }


        // 碰撞检测和表面绘制共用同一个瓶身半径。
        internal static float FlaskRadius(float height) =>
            Mathf.Lerp(.087f, .041f, Mathf.InverseLerp(.06f, .28f, height));

        private void MarkSolids()
        {
            for(int z=0;z<nz;z++) for(int x=0;x<nx;x++)
            {
                float px=min.x+x*Cell,pz=min.z+z*Cell,ground=Ground(px,pz);
                for(int y=0;y<ny;y++)
                {
                    float py=min.y+y*Cell;
                    // 越靠近瓶颈，锥形瓶半径越小。
                    float flask=FlaskRadius(py);
                    // 标记支撑面以下和瓶身内部的格子。
                    if(py<ground || (py>=0 && py<.32f && px*px+pz*pz<flask*flask))
                        solid[Index(x, y, z)] = true;
                }
            }
        }

        // 将网格坐标转成数组下标。
        private int Index(int x, int y, int z) => x + nx * (y + ny * z);

        private void AddSpan(Vector3 a,Vector3 b,float mass,float radius,bool color)
        {
            if(mass<=0) return;
            // 较长的泡沫段使用更多采样点。
            int count=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/(.6f*Cell)));
            // 让每个采样点分到等量的泡沫。
            for (int i = 0; i < count; i++)
            {
                Vector3 point = Vector3.Lerp(a, b, (i + .5f) / count);
                samples.Add((point, mass / count, radius, color));
            }
        }

        private void ResolveSolidBoundary()
        {
            // 把进入瓶身或桌面的泡沫移到附近。
            // 优先选择最近的空格接收泡沫。
            // 移动泡沫时保留其中的色素。
            int[] targets=new int[6];int limit=Mathf.Max(nx,Mathf.Max(ny,nz));
            for(int z=0;z<nz;z++) for(int y=0;y<ny;y++) for(int x=0;x<nx;x++)
            {
                // 只处理落入障碍物内且有泡沫的格子。
                int i=Index(x, y, z);if(!solid[i] || field[i]<=0) continue;
                int nearest=limit+1,count=0;
                // 沿六个方向寻找空格。
                foreach(Vector3Int direction in BoundaryDirections)
                for(int step=1;step<=Mathf.Min(nearest,limit);step++)
                {
                    int px=x+direction.x*step,py=y+direction.y*step,pz=z+direction.z*step;
                    if(px<0 || py<0 || pz<0 || px>=nx || py>=ny || pz>=nz) break;
                    int j=Index(px, py, pz);if(solid[j]) continue;
                    // 找到更近的空格时放弃较远的候选位置。
                    if(step<nearest) {nearest=step;count=0;}
                    targets[count++]=j;break;
                }
                if(count==0) throw new InvalidOperationException("No free foam boundary cell");
                // 把受阻的泡沫平均分给最近的空格。
                float mass=field[i]/count,color=dye[i]/count;
                for(int k=0;k<count;k++) {field[targets[k]]+=mass;dye[targets[k]]+=color;}
                // 清空原来被挡住的格子。
                field[i]=dye[i]=0;
            }
        }
        private void RelaxDensity()
        {
            // 只在附近分散挤得太紧的泡沫。
            // 一个格子移出多少，周围格子就接收多少。
            // 用数组下标的偏移量找到六个相邻格子。
            int[] offsets={-1,1,-nx,nx,-nx*ny,nx*ny};
            for(int pass=0;pass<32;pass++)
            {
                // 清空上一轮的变化量。
                Array.Clear(flux,0,size);Array.Clear(dyeFlux,0,size);
                for(int z=1;z<nz-1;z++) for(int y=1;y<ny-1;y++) for(int x=1;x<nx-1;x++)
                {
                    int i=Index(x, y, z);float value=field[i];
                    // 跳过障碍物和密度不高的格子。
                    if(solid[i] || value<=1.1f) continue;
                    float sum=0;
                    // 统计当前格与周围较空格子的密度差。
                    foreach(int offset in offsets) if(!solid[i+offset]) sum+=Mathf.Max(0,value-field[i+offset]);
                    if(sum<=0) continue;
                    // 每轮只移走一部分多余的泡沫。
                    float excess=(value-1.1f)*.4f,color=Mathf.Clamp01(dye[i]/value);
                    foreach(int offset in offsets)
                    {
                        int j=i+offset;if(solid[j]) continue;
                        // 让密度更低的格子多接收一些泡沫。
                        float transfer=excess*Mathf.Max(0,value-field[j])/sum;
                        // 按泡沫的染色比例一起移动色素。
                        flux[i]-=transfer;flux[j]+=transfer;dyeFlux[i]-=transfer*color;dyeFlux[j]+=transfer*color;
                    }
                }
                // 等所有格子都算完再统一更新密度。
                for(int i=0;i<size;i++) {field[i]+=flux[i];dye[i]+=dyeFlux[i];}
            }
        }
        // 清空泡沫表面和测量数据。
        public void Reset()
        {
            mesh.Clear();
            MeshVolume = RelativeVolumeError = NearThickness = OuterThickness = DisconnectedFraction = 0;
        }
        public void Dispose()
        {
            if(!mesh) return;
            // 根据是否正在运行选择合适的方式释放网格。
            if(Application.isPlaying) UnityEngine.Object.Destroy(mesh); else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}
