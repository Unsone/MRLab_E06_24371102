using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // 用一串相连的点表示泡沫，落地后仍保留原来的点。
    // 落地后泡沫仍会受重力影响，沿堆积面缓慢移动。
    [RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
    public sealed partial class ViscousFoam : MonoBehaviour
    {
        public Material whiteMaterial,dyedMaterial;
        public BoxCollider supportTable;
        // 从瓶口开始生成泡沫。
        public Vector3 nozzle=new Vector3(0,.32f,0);
        // 设定一整份反应最多喷出的泡沫体积。
        public const float FullBatchVolume=.060f;
        private const float Gravity=12f;
        private const float FallingGravity=54f;
        // 设定泡沫落地后开始减速和停止移动的时间。
        private const float SettleStart=3f,SettleEnd=9f;
        public const float FinalExpansion=.35f;

        // 落地与碰撞见 FoamContacts，测试统计见 FoamMeasurements。
        // 每段泡沫的运动数据放在一起。
        private sealed class Motion
        {
            public Vector3 previous;
            public Vector2 bend, drift;
            public float born, speed, baseRadius, radius, fallSpeed;
            public float landedAt = -1;
            public bool landed => landedAt >= 0;
        }

        private readonly List<Motion> motion = new();
        // 这四组数据直接交给表面脚本绘制。
        private readonly List<Vector3> points = new();
        private readonly List<float> volumes = new(), expandedVolumes = new();
        private readonly List<bool> dyed = new();
        private FoamVolumeSurface surface;
        private float targetVolume, age, lastEmissionTime, nextRender, emissionOrigin;
        private bool currentDye, producing, dirty;
        public float EmittedVolume { get; private set; }
        public float DepositedVolume { get; private set; }
        public float ExpansionVolume { get; private set; }
        public float ExpandedVolume=>EmittedVolume+ExpansionVolume;

        private void Awake()
        {
            // 设置白色和有色泡沫的材质。
            GetComponent<MeshRenderer>().sharedMaterials=new[]{whiteMaterial,dyedMaterial};
            // 创建将采样点连成泡沫表面的对象。
            surface=new FoamVolumeSurface(transform,GetComponent<MeshFilter>());
        }
        // 根据反应进度设置当前应该生成的泡沫总体积。
        public void SetProduction(float amount,bool colored,bool active)
        {
            targetVolume = Mathf.Clamp01(amount) * FullBatchVolume;
            currentDye = colored;
            producing = active;
        }

        public void ResetFoam()
        {
            // 清空所有泡沫段。
            motion.Clear();
            points.Clear();
            volumes.Clear();
            expandedVolumes.Clear();
            dyed.Clear();
            heightCache.Clear();
            surface?.Reset();
            // 清零喷发计时和体积。
            targetVolume = age = lastEmissionTime = nextRender = emissionOrigin = 0;
            EmittedVolume = DepositedVolume = ExpansionVolume = 0;
            dirty = producing = false;
            ResetMeasurements();
        }

        private void FixedUpdate()
        {
            surface.SupportTable = supportTable;
            float dt = Time.fixedDeltaTime;
            age += dt;

            // 只生成反应中新增加的泡沫。
            float addition = targetVolume - EmittedVolume;
            if (addition > .0000001f) Emit(addition, dt);
            if (points.Count == 0) return;

            UpdateExpansion();
            BuildHeightCache();
            // 空中的泡沫沿弧线飞行，落地后沿坡面缓慢流动。
            for (int i = 0; i < points.Count; i++)
            {
                if (motion[i].landed) Settle(i, dt);
                else Fly(i);
            }
            // 拉近相邻段，避免泡沫柱中途断开。
            KeepConnected();
            CheckLanding();
            RelaxContacts(dt);
            MeasurePile();
            dirty = true;
        }

        private void Emit(float addition, float dt)
        {
            // 计算距离上次喷出泡沫过去了多久。
            float interval=lastEmissionTime>0?Mathf.Max(dt,age-lastEmissionTime):dt;
            // 记下首次喷发的时间。
            if(points.Count==0) emissionOrigin=age-interval;
            // 根据每秒新增的泡沫体积估算喷出速度。
            float velocity=Mathf.Clamp(5.4f*Mathf.Sqrt(addition/interval/(FullBatchVolume*.8f)),.65f,5.6f);
            // 初次喷发较强，随后降低喷速。
            float pulse=1-.72f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,.65f,age-emissionOrigin));
            velocity*=pulse;
            // 喷得越快，就把新泡沫分成越多小段。
            int count=Mathf.Max(1,Mathf.CeilToInt(velocity*interval/.04f));
            // 将新增体积平均分给每段泡沫。
            float volume=addition/count,length=Mathf.Max(.012f,velocity*interval/count);
            float radius = Mathf.Clamp(Mathf.Sqrt(volume / (Mathf.PI * length)), .018f, .075f);
            for (int n = 0; n < count; n++)
            {
                // 在本次时间步内错开各段的出生时刻。
                float born = age - interval * (1 - (n + .5f) / count);
                motion.Add(new Motion {
                    born = born, speed = velocity, baseRadius = radius,
                    bend = Bend(born - emissionOrigin)
                });
                points.Add(nozzle);
                volumes.Add(volume);
                expandedVolumes.Add(volume);
                dyed.Add(currentDye);
            }
            lastEmissionTime = age;
            EmittedVolume += addition;
        }

        private void UpdateExpansion()
        {
            ExpansionVolume = 0;
            for (int i = 0; i < points.Count; i++)
            {
                var part = motion[i];
                part.previous = points[i];
                // 落地后用 3.5 秒逐渐膨胀到原体积的 135%。
                float progress = part.landed ? (age - part.landedAt) / 3.5f : 0;
                float scale = 1 + FinalExpansion * Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
                expandedVolumes[i] = volumes[i] * scale;
                part.radius = part.baseRadius * Mathf.Pow(scale, 1f / 3f);
                ExpansionVolume += expandedVolumes[i] - volumes[i];
            }
        }

        private void Fly(int i)
        {
            var part = motion[i];
            float life = age - part.born;
            float v = part.speed;
            float apex = v / Gravity;
            // 接近最高点时逐渐向侧面弯曲。
            float turn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(apex * .72f, apex + .19f, life));
            Vector2 lateral = part.bend * turn;
            // 上升和回落分别使用原来的加速度。
            float descent = Mathf.Max(0, life - apex);
            float height = life <= apex
                ? v * life - .5f * Gravity * life * life
                : .5f * v * v / Gravity - .5f * FallingGravity * descent * descent;
            points[i] = nozzle + new Vector3(lateral.x, height, lateral.y);
            if (life < apex * .65f) BaseJetDeviation = Mathf.Max(BaseJetDeviation, lateral.magnitude);
        }

        private void KeepConnected()
        {
            for(int pass=0;pass<5;pass++)
            for(int i=1;i<points.Count;i++)
            {
                Vector3 delta=points[i]-points[i-1];
                // 限制相邻两段泡沫之间的距离。
                float length=delta.magnitude,limit=Mathf.Max(.04f,(motion[i].radius+motion[i-1].radius)*.90f);
                if(length<=limit) continue;
                // 拉近相邻泡沫时固定已落地的部分。
                float wa=motion[i].landed?0:1,wb=motion[i-1].landed?0:1;
                if(wa+wb==0) continue;
                // 算出本次需要拉近多少距离。
                Vector3 correction=delta*((length-limit)/length*.65f/(wa+wb));
                if(age-motion[i].born>.08f) points[i]-=correction*wa;
                if(age-motion[i-1].born>.08f) points[i-1]+=correction*wb;
            }
        }

        private void CheckLanding()
        {
            for(int i=0;i<points.Count;i++)
            {
                // 只对正在下落且还没落地的泡沫检查接触。
                var part = motion[i];
                if(part.landed || age-part.born<part.speed/Gravity) continue;
                Vector3 p=points[i];
                // 让落下的泡沫避开瓶壁。
                ProjectFlask(ref p,part.radius,part.bend);
                // 寻找下方能托住这段泡沫的表面。
                float support=Support(p.x,p.z,part.radius,part.previous.y+part.radius*2);
                if(p.y<=support+part.radius)
                {
                    // 限制首次接触时泡沫向上跳动的距离。
                    p.y=Mathf.Min(support+part.radius,part.previous.y+.015f);
                    // 记下首次落地的时间和体积。
                    part.landedAt = age;
                    DepositedVolume += volumes[i];
                    // 记录高速喷出的泡沫最长下落时间。
                    if(part.speed>4.5f) LongestBurstDescent=Mathf.Max(LongestBurstDescent,age-part.born-part.speed/Gravity);
                }
                points[i]=p;
            }
        }

        private static Vector2 Bend(float born)
        {
            float t=born*1.25f; int k=Mathf.FloorToInt(t);
            // 在两个方向间平滑过渡，让泡沫柱自然弯曲。
            Vector2 direction=Vector2.Lerp(Direction(k),Direction(k+1),Mathf.SmoothStep(0,1,t-k)).normalized;
            // 用连续变化的噪声调整弯曲幅度。
            return direction*(.15f+.025f*Mathf.PerlinNoise(born*.8f,7.13f));
        }
        private static Vector2 Direction(int seed)
        {
            // 用同一个种子生成可重复的数值。
            uint hash=unchecked((uint)(seed+173)*747796405u+2891336453u);
            hash=((hash>>((int)(hash>>28)+4))^hash)*277803737u; hash=(hash>>22)^hash;
            // 将数值换算成绕瓶口的角度。
            float angle=(hash&65535)/65535f*Mathf.PI*2;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }
        private void LateUpdate()
        {
            // 形状没有变化或还没到更新时间时跳过绘制。
            if(!dirty || Time.unscaledTime<nextRender) return;
            // 两次绘制至少间隔 0.05 秒。
            RefreshSurface(); nextRender=Time.unscaledTime+.05f;
        }
        // 按需要选择膨胀前或膨胀后的体积重建表面。
        public void RefreshSurface(bool includeExpansion=true)
        {
            surface.Rebuild(points, includeExpansion ? expandedVolumes : volumes, dyed,
                includeExpansion ? ExpandedVolume : EmittedVolume, producing ? nozzle : (Vector3?)null);
            dirty = false;
        }
        // 物体销毁时释放泡沫表面网格。
        private void OnDestroy() { surface?.Dispose(); }
    }
}
