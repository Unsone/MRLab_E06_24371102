using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    public sealed partial class ViscousFoam
    {
        // 保存周围的堆积高度，方便快速查询。
        private readonly Dictionary<Vector2Int,float> heightCache=new Dictionary<Vector2Int,float>();
        // 将附近的泡沫分到同一格，方便检查接触。
        private readonly Dictionary<Vector3Int,List<int>> cells=new Dictionary<Vector3Int,List<int>>();
        private readonly Stack<List<int>> pool=new Stack<List<int>>();

        // 让落地的泡沫先下沉，再沿堆积面慢慢铺开。
        private void Settle(int i, float dt)
        {
            var part = motion[i];
            Vector3 p = points[i];
            float mobility = Mobility(i);
            float yielding = Mathf.Exp(-(age - part.landedAt) / 2f);
            float creep = (.018f + .12f * yielding) * mobility;

            // 下方出现空隙时恢复下落。
            float gap = p.y - SupportBelow(i) - part.radius * .65f;
            part.fallSpeed = gap > .025f ? Mathf.Min(.65f, part.fallSpeed + Gravity * dt) : 0;
            if (mobility == 0 && part.fallSpeed == 0) { part.drift = Vector2.zero; return; }
            creep = Mathf.Max(creep, Mathf.Min(part.fallSpeed, Mathf.Max(0, gap) / dt));

            // 比较四周的高度，确定往哪边流。
            const float probe = .04f;
            Vector2 slope = new Vector2(
                HeightAt(p.x + probe, p.z) - HeightAt(p.x - probe, p.z),
                HeightAt(p.x, p.z + probe) - HeightAt(p.x, p.z - probe)) / (2 * probe);
            float speed = (.014f + .045f * yielding) * mobility * Mathf.Clamp01((slope.magnitude - .6f) / 2);
            part.drift = Vector2.Lerp(part.drift, -slope.normalized * speed, 1 - Mathf.Exp(-dt / .5f));
            points[i] += new Vector3(part.drift.x, -creep, part.drift.y) * dt;
        }

        private void RelaxContacts(float dt)
        {
            // 把清空的列表存起来供下一次使用。
            foreach(var bucket in cells.Values) { bucket.Clear(); pool.Push(bucket); }
            cells.Clear();
            const float cell=.16f;
            for(int i=0;i<points.Count;i++)
            {
                if(!motion[i].landed) continue;
                Vector3Int key=Vector3Int.FloorToInt(points[i]/cell);
                // 在当前格及周围格子中寻找已落地的泡沫。
                for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++) for(int z=-1;z<=1;z++)
                {
                    if(!cells.TryGetValue(key+new Vector3Int(x,y,z),out var neighbors)) continue;
                    foreach(int j in neighbors)
                    {
                        // 跳过同一条泡沫上紧挨着的点。
                        if(i-j<4) continue;
                        Vector3 delta=points[i]-points[j];
                        float distance=delta.magnitude,contact=(motion[i].radius+motion[j].radius)*.88f;
                        // 两段泡沫没有重叠时跳过。
                        if(distance>=contact) continue;
                        Vector3 normal=distance>.00001f?delta/distance:new Vector3(.3f,.7f,.2f).normalized;
                        float wi=Mobility(i),wj=Mobility(j);
                        // 限制这一步能将泡沫推开多远。
                        float correction=Mathf.Min((contact-distance)*.18f,.014f*dt);
                        // 按各自还能移动的程度把两段泡沫缓慢推开。
                        points[i]+=normal*correction*wi; points[j]-=normal*correction*wj;
                    }
                }
                // 优先使用之前存好的空列表。
                if(!cells.TryGetValue(key,out var bucket))
                { bucket=pool.Count>0?pool.Pop():new List<int>(); cells.Add(key,bucket); }
                // 记下这段泡沫，供后面的点检查碰撞。
                bucket.Add(i);
            }
            for(int i=0;i<points.Count;i++)
            {
                var part = motion[i];
                if (!part.landed) continue;
                Vector3 p = points[i];
                // 刚着地时直接落到接触面，之后限制每步移动距离。
                bool justLanded = age - part.landedAt < dt * .5f;
                float step = 0;
                if (!justLanded)
                {
                    float mobility = Mobility(i);
                    if (mobility == 0 && part.fallSpeed == 0)
                    {
                        points[i] = part.previous;
                        continue;
                    }
                    float creep = (.035f + .15f * Mathf.Exp(-(age - part.landedAt) / 2f)) * mobility;
                    float fall = part.fallSpeed > 0 ? part.fallSpeed + .02f : 0;
                    step = Mathf.Max(creep, fall) * dt;
                    p = Vector3.MoveTowards(part.previous, p, step);
                }
                // 让新旧泡沫都避开桌面和瓶身。
                p.y = Mathf.Max(p.y, surface.Ground(p.x, p.z) + part.radius * .55f);
                ProjectFlask(ref p, part.radius, part.bend);
                points[i] = justLanded ? p : Vector3.MoveTowards(part.previous, p, step);
            }
        }
        // 泡沫落地越久，允许移动的程度越小。
        private float Mobility(int i)=>1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(SettleStart,SettleEnd,age-motion[i].landedAt));
        private void ProjectFlask(ref Vector3 p,float radius,Vector2 fallback)
        {
            if(p.y<0 || p.y>.46f) return;
            // 根据当前高度估算瓶身半径。
            float vessel=FoamVolumeSurface.FlaskRadius(p.y);
            // 在瓶口上方逐渐放宽限制，留出喷发空间。
            float minimum=(vessel+radius*.75f)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f,.46f,p.y)));
            Vector2 radial=new Vector2(p.x,p.z);
            if(radial.magnitude>=minimum) return;
            // 沿瓶身向外推到允许的最小距离。
            radial=(radial.sqrMagnitude>.00001f?radial.normalized:fallback.normalized)*minimum;
            p.x=radial.x;p.z=radial.y;
        }

        // 空中落下时看当前泡沫堆，落地后按上一步的位置检查支撑。
        private float SupportBelow(int i)
        {
            var part = motion[i];
            return Support(part.previous.x, part.previous.z, part.radius, float.PositiveInfinity, i);
        }

        private float Support(float x, float z, float radius, float ceiling, int settledIndex = -1)
        {
            float height = surface.Ground(x, z);
            bool settled = settledIndex >= 0;
            float reachScale = settled ? .78f : .86f;
            float bottom = settled ? radius * .65f : radius;
            for (int i = 0; i < points.Count; i++)
            {
                var other = motion[i];
                if (!other.landed || age - other.landedAt < .06f) continue;
                Vector3 p = settled ? other.previous : points[i];
                // 已落地的泡沫不能靠自己或上方的泡沫支撑。
                if (settled && (Mathf.Abs(i - settledIndex) < 3 ||
                    p.y > motion[settledIndex].previous.y - radius * .5f)) continue;
                float dx = x - p.x, dz = z - p.z;
                float reach = (other.radius + radius) * reachScale;
                float square = reach * reach - dx * dx - dz * dz;
                if (square <= 0) continue;
                // 取允许高度内最高的支撑点。
                float top = p.y + Mathf.Sqrt(square) - bottom;
                if (top <= ceiling) height = Mathf.Max(height, top);
            }
            return height;
        }

        private void BuildHeightCache()
        {
            // 按每格 4 厘米重新记录堆积高度。
            heightCache.Clear(); const float cell=.04f;
            for(int i=0;i<points.Count;i++)
            {
                if(!motion[i].landed) continue;
                Vector3 p=points[i]; int cx=Mathf.RoundToInt(p.x/cell),cz=Mathf.RoundToInt(p.z/cell);
                int reach=Mathf.CeilToInt(motion[i].radius/cell);
                // 遍历这段泡沫覆盖的格子。
                for(int x=cx-reach;x<=cx+reach;x++) for(int z=cz-reach;z<=cz+reach;z++)
                {
                    float dx=x*cell-p.x,dz=z*cell-p.z,sqr=motion[i].radius*motion[i].radius-dx*dx-dz*dz;
                    if(sqr<0) continue;
                    var key=new Vector2Int(x,z); float top=p.y+Mathf.Sqrt(sqr);
                    // 每个位置只保留最高的表面。
                    if(!heightCache.TryGetValue(key,out float old) || top>old) heightCache[key]=top;
                }
            }
        }
        private float HeightAt(float x,float z)
        {
            var key=new Vector2Int(Mathf.RoundToInt(x/.04f),Mathf.RoundToInt(z/.04f));
            // 没有堆积记录时使用桌面或地面高度。
            float result=heightCache.TryGetValue(key,out float value)?value:surface.Ground(x,z);
            // 把瓶身所在区域视为高处，让泡沫绕开它。
            if(x*x+z*z<.11f*.11f) result=Mathf.Max(result,.34f);
            return result;
        }
    }
}
