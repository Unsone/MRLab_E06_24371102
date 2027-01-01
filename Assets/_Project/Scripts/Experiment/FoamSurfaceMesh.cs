using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    public sealed partial class FoamVolumeSurface
    {
        private readonly List<Vector3> vertices=new List<Vector3>(), normals=new List<Vector3>();
        private readonly List<Vector2> uv=new List<Vector2>();
        private readonly List<bool> vertexDye=new List<bool>();
        private readonly List<int> white=new List<int>(),colored=new List<int>();
        // 相邻三角形共用同一条边上的交点。
        private readonly Dictionary<long,int> edges=new Dictionary<long,int>();
        private readonly int[] corners=new int[8],inside=new int[4],outside=new int[4];
        private static readonly int[,] Tetrahedra={{0,5,1,6},{0,1,2,6},{0,2,3,6},{0,3,7,6},{0,7,4,6},{0,4,5,6}};
        private double signedVolume;

        // 把网格下标换算为空间位置。
        private Vector3 Position(int index)=>min+new Vector3(index%nx,index/nx%ny,index/(nx*ny))*Cell;
        private Vector3 Gradient(int index)
        {
            int x=index%nx,y=index/nx%ny,z=index/(nx*ny);
            // 比较各方向两侧的密度，求出密度变化的方向。
            int plane = nx * ny;
            float dx = field[index + (x < nx - 1 ? 1 : 0)] - field[index - (x > 0 ? 1 : 0)];
            float dy = field[index + (y < ny - 1 ? nx : 0)] - field[index - (y > 0 ? nx : 0)];
            float dz = field[index + (z < nz - 1 ? plane : 0)] - field[index - (z > 0 ? plane : 0)];
            return new Vector3(dx, dy, dz);
        }
        private float Extract()
        {
            // 清空上一次生成的三角形和交点。
            signedVolume = 0;
            vertices.Clear();
            normals.Clear();
            uv.Clear();
            vertexDye.Clear();
            white.Clear();
            colored.Clear();
            edges.Clear();
            for(int z=0;z<nz-1;z++) for(int y=0;y<ny-1;y++) for(int x=0;x<nx-1;x++)
            {
                int a=Index(x, y, z),plane=nx*ny;
                // 找到当前立方体的八个角。
                corners[0]=a; corners[1]=a+1; corners[2]=a+1+nx; corners[3]=a+nx;
                corners[4]=a+plane; corners[5]=a+plane+1; corners[6]=a+plane+1+nx; corners[7]=a+plane+nx;
                int count=0; for(int k=0;k<8;k++) if(field[corners[k]]>=iso) count++;
                // 整个格子都在泡沫内部或外部时跳过。
                if(count==0 || count==8) continue;
                // 将每个立方体拆成六个四面体。
                for(int t=0;t<6;t++)
                {
                    int ni=0,no=0; Vector3 inward=Vector3.zero,outward=Vector3.zero;
                    // 根据密度将四个角分到泡沫内外两组。
                    for(int k=0;k<4;k++)
                    {
                        int index=corners[Tetrahedra[t,k]];
                        if(field[index]>=iso) { inside[ni++]=index; inward+=Position(index); }
                        else { outside[no++]=index; outward+=Position(index); }
                    }
                    if(ni==0 || no==0) continue;
                    // 从内部点的中心指向外部点的中心，得到朝外的方向。
                    Vector3 direction=outward/no-inward/ni;
                    // 只有一个角单独在一侧时生成一个三角形。
                    if (ni == 1 || ni == 3)
                    {
                        int tip = ni == 1 ? inside[0] : outside[0];
                        int[] rest = ni == 1 ? outside : inside;
                        Triangle(Vertex(tip, rest[0]), Vertex(tip, rest[1]), Vertex(tip, rest[2]), direction);
                    }
                    else
                    {
                        // 内外各两个角时，四个交点组成一个四边形。
                        int p = Vertex(inside[0], outside[0]);
                        int q = Vertex(inside[0], outside[1]);
                        int r = Vertex(inside[1], outside[0]);
                        int s = Vertex(inside[1], outside[1]);
                        // 沿同一条对角线拆成两个三角形。
                        Triangle(p, q, r, direction);
                        Triangle(q, s, r, direction);
                    }
                }
            }
            return (float)Math.Abs(signedVolume);
        }

        private void Triangle(int ia, int ib, int ic, Vector3 outward)
        {
            Vector3 a = vertices[ia], b = vertices[ib], c = vertices[ic];
            // 检查三角形是否朝向泡沫内部。
            bool reverse=Vector3.Dot(Vector3.Cross(b-a,c-a),outward)<0;
            // 累加这个面对应的带符号体积。
            signedVolume+=(reverse?-1:1)*Vector3.Dot(a,Vector3.Cross(b,c))/6.0;
            // 用三个顶点中占多数的颜色决定面片颜色。
            var triangles=(vertexDye[ia]?1:0)+(vertexDye[ib]?1:0)+(vertexDye[ic]?1:0)>=2?colored:white;
            // 调整顶点顺序，让三角形朝外。
            triangles.Add(ia); triangles.Add(reverse?ic:ib); triangles.Add(reverse?ib:ic);
        }
        private int Vertex(int a, int b)
        {
            // 无论从哪端开始，同一条边都使用同一个编号。
            long key=((long)Mathf.Min(a,b)<<32)|(uint)Mathf.Max(a,b);
            // 其他面用过这个交点时直接复用。
            if(edges.TryGetValue(key,out int index)) return index;
            index=vertices.Count; edges.Add(key,index);
            // 计算交点在这条边上的位置比例。
            float t=(iso-field[a])/(field[b]-field[a]);
            // 只在首次遇到这条边时计算交点。
            Vector3 point = Vector3.LerpUnclamped(Position(a), Position(b), t);
            // 根据密度变化方向计算表面法向量。
            vertices.Add(point); normals.Add(-Vector3.LerpUnclamped(Gradient(a),Gradient(b),t).normalized);
            // 设置泡沫表面的贴图坐标。
            uv.Add(new Vector2(point.x*3+point.y,point.z*3+point.y));
            // 染色量超过一半时将这个顶点标为有色。
            vertexDye.Add(Mathf.LerpUnclamped(dye[a],dye[b],t)>iso*.5f); return index;
        }
    }
}
