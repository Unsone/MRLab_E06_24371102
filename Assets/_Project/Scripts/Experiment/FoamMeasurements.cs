using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    public sealed partial class ViscousFoam
    {
        // 这些数据供自动检查读取，不参与泡沫运动。
        private float crestPeak, crestPeakAge;
        // 记录整次反应的峰值，倾倒结束时第一股泡沫可能已经回落。
        public float PeakHeight => crestPeak;
        public int PointCount=>points.Count;
        public float LongestBurstDescent { get; private set; }
        public float CrestDropDuration { get; private set; }
        // 用喷出量减去落地量，估算空中的泡沫体积。
        public float AirborneVolume=>Mathf.Max(0,EmittedVolume-DepositedVolume);
        public float MeshVolume=>surface.MeshVolume;
        public float VolumeError=>surface.RelativeVolumeError;
        public float DisconnectedFraction=>surface.DisconnectedFraction;
        public float NearThickness=>surface.NearThickness;
        public float OuterThickness=>surface.OuterThickness;
        public float HighestPoint { get; private set; }
        public float DepositedFraction=>EmittedVolume>0?Mathf.Clamp01(DepositedVolume/EmittedVolume):0;
        public int OccupiedQuadrants { get; private set; }
        public float PileHeight { get; private set; }
        public int OutsideTrayCount { get; private set; }
        public int FloorDepositCount { get; private set; }
        public float OutsideTrayVolume { get; private set; }
        public int DepositVertexCount=>surface.VertexCount;
        public Vector3 PointPosition(int i)=>points[i];
        public bool IsDeposited(int i)=>motion[i].landed;
        // 计算这段泡沫已经落地多久。
        public float TimeSinceContact(int i)=>motion[i].landed?age-motion[i].landedAt:0;
        // 检查下方是否有物体托住这段泡沫。
        public bool IsSupported(int i)=>motion[i].landed && points[i].y-SupportBelow(i)-motion[i].radius*.65f<.025f;
        public float BaseJetDeviation { get; private set; }
        public float MaximumStep { get; private set; }
        public float DepositedCentreHeight { get; private set; }
        // 查询这个位置最高的支撑面。
        public float SupportHeight(float x,float z)=>Support(x,z,0,float.PositiveInfinity);

        private void ResetMeasurements()
        {
            HighestPoint = PileHeight = OutsideTrayVolume = DepositedCentreHeight = 0;
            BaseJetDeviation = MaximumStep = LongestBurstDescent = 0;
            crestPeak = crestPeakAge = CrestDropDuration = 0;
            OccupiedQuadrants = OutsideTrayCount = FloorDepositCount = 0;
        }

        private void MeasurePile()
        {
            HighestPoint=PileHeight=0; int mask=0;
            OutsideTrayCount=FloorDepositCount=0; OutsideTrayVolume=DepositedCentreHeight=0;
            for(int i=0;i<points.Count;i++)
            {
                // 记录所有泡沫的最高点。
                HighestPoint=Mathf.Max(HighestPoint,points[i].y+motion[i].radius);
                if(!motion[i].landed) continue;
                // 只统计已落地泡沫的堆积高度。
                PileHeight=Mathf.Max(PileHeight,points[i].y+motion[i].radius);
                DepositedCentreHeight+=points[i].y*volumes[i];
                if(age-motion[i].landedAt>.25f && motion[i].fallSpeed==0) MaximumStep=Mathf.Max(MaximumStep,Vector3.Distance(motion[i].previous,points[i]));
                // 标记瓶子周围的哪个区域有泡沫。
                mask|=1<<((points[i].x>=0?1:0)+(points[i].z>=0?2:0));
                Vector3 world=transform.TransformPoint(points[i]);
                // 统计落在原托盘范围外的泡沫，供测试使用。
                if(Mathf.Abs(world.x)>.41f || Mathf.Abs(world.z-.1f)>.39f)
                { OutsideTrayCount++; OutsideTrayVolume+=volumes[i]; }
                // 统计落到地面的泡沫段数。
                if(surface.Ground(points[i].x,points[i].z)<-.5f) FloorDepositCount++;
            }
            // 按各段体积加权求出泡沫堆的平均高度。
            if(DepositedVolume>0) DepositedCentreHeight/=DepositedVolume;
            // 出现新的最高点时记下时间。
            if(HighestPoint>crestPeak) {crestPeak=HighestPoint;crestPeakAge=age;CrestDropDuration=0;}
            // 记录最高点降到峰值七成所用的时间。
            else if(CrestDropDuration==0 && crestPeak>.9f && HighestPoint<crestPeak*.7f) CrestDropDuration=age-crestPeakAge;
            OccupiedQuadrants=0; for(int i=0;i<4;i++) if((mask&(1<<i))!=0) OccupiedQuadrants++;
        }
    }

    public sealed partial class FoamVolumeSurface
    {
        public float MeshVolume { get; private set; }
        public float RelativeVolumeError { get; private set; }
        public int VertexCount=>mesh.vertexCount;
        public float NearThickness { get; private set; }
        public float OuterThickness { get; private set; }
        public float DisconnectedFraction { get; private set; }

        private void MeasureThickness()
        {
            double near=0,outer=0; int nc=0,oc=0;
            for(int z=0;z<nz;z++) for(int x=0;x<nx;x++)
            {
                float px=min.x+x*Cell,pz=min.z+z*Cell,r=Mathf.Sqrt(px*px+pz*pz),height=0;
                // 只测量瓶子周围指定范围内的泡沫。
                if(r<.10f || r>.39f) continue;
                // 沿竖直方向累加有泡沫的各层厚度。
                for(int y=0;y<ny;y++) if(field[Index(x, y, z)]>=iso) height+=Cell;
                // 分开统计近处和远处的泡沫厚度。
                if(r<.22f) { near+=height; nc++; } else if(r>.29f) { outer+=height; oc++; }
            }
            // 分别求出两个区域的平均厚度。
            NearThickness=nc>0?(float)(near/nc):0; OuterThickness=oc>0?(float)(outer/oc):0;
        }
        private void MeasureConnectivity()
        {
            var groups = new[] { white, colored };
            int[] parent=new int[vertices.Count];
            // 开始时让每个顶点单独成组。
            for(int i=0;i<parent.Length;i++) parent[i]=i;
            foreach (var triangles in groups)
                for(int i=0;i<triangles.Count;i+=3)
                {
                    // 将同一个三角形的三个顶点归到一组。
                    int root=Root(parent,triangles[i]);
                    parent[Root(parent,triangles[i+1])]=root;
                    parent[Root(parent,triangles[i+2])]=root;
                }
            // 分别计算每一块相连泡沫的体积。
            var componentVolumes=new Dictionary<int,double>();
            foreach (var triangles in groups)
                for(int i=0;i<triangles.Count;i+=3)
                {
                    int root=Root(parent,triangles[i]);
                    componentVolumes.TryGetValue(root,out double volume);
                    Vector3 a = vertices[triangles[i]];
                    Vector3 b = vertices[triangles[i + 1]];
                    Vector3 c = vertices[triangles[i + 2]];
                    componentVolumes[root] = volume + Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
                }
            double total=0,largest=0;
            foreach (double value in componentVolumes.Values)
            {
                double volume = Math.Abs(value);
                total += volume;
                largest = Math.Max(largest, volume);
            }
            // 计算最大一块以外的泡沫占总体积的比例。
            DisconnectedFraction=total>0?(float)(1-largest/total):0;
        }
        private static int Root(int[] parent,int index)
        {
            // 沿连接关系找到组的根节点，顺便缩短下次查找路径。
            while(parent[index]!=index) { parent[index]=parent[parent[index]];index=parent[index]; }
            return index;
        }
    }
}
