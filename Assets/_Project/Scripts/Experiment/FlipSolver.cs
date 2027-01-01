using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // 在交错网格上用 PIC 和 FLIP 两种方法更新流速。
    // 容器碰撞和液体显示由外部脚本处理。
    public sealed class FlipSolver
    {
        // 每个粒子都记录位置和速度。
        public struct Particle { public Vector3 position, velocity; }
        public readonly List<Particle> particles = new List<Particle>();
        public readonly int resolution;
        public readonly float spacing;
        public Vector3 origin;
        // 设置速度更新中 FLIP 所占的比例。
        public float flipRatio = .95f;
        public int pressureIterations = 60;
        private readonly float[][] velocity, oldVelocity, weights;
        private readonly float[] pressure, divergence;
        // 标记哪些格子里有液体。
        private readonly bool[] fluid;
        // 把三个方向的速度分别存在对应的格子面上。
        private readonly Vector3[] offsets = { new Vector3(0, .5f, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, .5f, 0) };

        public FlipSolver(int resolution, float spacing, Vector3 origin)
        {
            // 检查格子数量和间距是否有效。
            if (resolution < 4 || spacing <= 0) throw new ArgumentOutOfRangeException();
            this.resolution = resolution; this.spacing = spacing; this.origin = origin;
            // 计算整个网格的格子数。
            int count = resolution * resolution * resolution;
            // 为三个方向的速度分配空间。
            velocity = new float[3][]; oldVelocity = new float[3][]; weights = new float[3][];
            for (int a = 0; a < 3; a++) { velocity[a] = new float[count]; oldVelocity[a] = new float[count]; weights[a] = new float[count]; }
            // 为每个格子保存压力和流动数据。
            pressure = new float[count]; divergence = new float[count]; fluid = new bool[count];
        }

        // 把三维格子坐标换成一维数组下标。
        private int Index(int x, int y, int z) => (z * resolution + y) * resolution + x;
        // 留出最外层格子作为边界。
        private bool Inside(int x, int y, int z) => x > 0 && y > 0 && z > 0 && x < resolution - 1 && y < resolution - 1 && z < resolution - 1;

        // 用相同的三线性插值权重在粒子和网格之间传递速度。
        private float Transfer(float[] field, float[] mass, Vector3 position, int axis, bool scatter, float value = 0)
        {
            // 将位置换算成当前方向对应的网格坐标。
            Vector3 grid = (position - origin) / spacing - offsets[axis];
            int x = Mathf.FloorToInt(grid.x), y = Mathf.FloorToInt(grid.y), z = Mathf.FloorToInt(grid.z);
            Vector3 f = grid - new Vector3(x, y, z);
            float result = 0;
            // 遍历周围八个网格点。
            for (int k = 0; k < 2; k++) for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++)
            {
                int xx = Mathf.Clamp(x + i, 0, resolution - 1), yy = Mathf.Clamp(y + j, 0, resolution - 1), zz = Mathf.Clamp(z + k, 0, resolution - 1);
                // 离粒子越近的点分到的权重越大。
                float w = (i == 0 ? 1 - f.x : f.x) * (j == 0 ? 1 - f.y : f.y) * (k == 0 ? 1 - f.z : f.z);
                int index = Index(xx, yy, zz);
                // 把粒子速度按权重分给网格点。
                if (scatter) { field[index] += value * w; mass[index] += w; }
                // 从网格点按权重取回速度。
                else result += field[index] * w;
            }
            return result;
        }

        public void Step(float dt, Action<int, Vector3, Vector3> boundaryCallback = null)
        {
            // 检查时间步长是否有效。
            if (dt <= 0 || !float.IsFinite(dt)) throw new ArgumentOutOfRangeException(nameof(dt));
            // 清除上一步的网格数据。
            Array.Clear(fluid, 0, fluid.Length); Array.Clear(pressure, 0, pressure.Length);
            for (int a = 0; a < 3; a++) { Array.Clear(velocity[a], 0, fluid.Length); Array.Clear(weights[a], 0, fluid.Length); }
            foreach (var p in particles)
            {
                Vector3 c = (p.position - origin) / spacing;
                int x = Mathf.FloorToInt(c.x), y = Mathf.FloorToInt(c.y), z = Mathf.FloorToInt(c.z);
                // 将粒子所在的格子标记为有液体。
                if (Inside(x, y, z)) fluid[Index(x, y, z)] = true;
                // 将粒子在三个方向上的速度传给网格。
                for (int a = 0; a < 3; a++) Transfer(velocity[a], weights[a], p.position, a, true, p.velocity[a]);
            }
            for (int a = 0; a < 3; a++)
                for (int i = 0; i < fluid.Length; i++)
                {
                    // 按总权重求出格子面上的平均速度。
                    if (weights[a][i] > 0) velocity[a][i] /= weights[a][i];
                    // 保存受力前的速度。
                    oldVelocity[a][i] = velocity[a][i];
                    // 计算重力对速度的影响。
                    if (weights[a][i] > 0) velocity[a][i] += Physics.gravity[a] * dt;
                }
            // 阻止液体穿过网格外壁。
            SetDomainBoundary();
            for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
            {
                int i = Index(x, y, z);
                // 计算流出和流入的差值，得到速度散度。
                divergence[i] = (velocity[0][Index(x + 1, y, z)] - velocity[0][i] + velocity[1][Index(x, y + 1, z)] - velocity[1][i] + velocity[2][Index(x, y, z + 1)] - velocity[2][i]) / spacing;
            }
            // 反复更新压力，让流入量和流出量尽量相等。
            for (int iteration = 0; iteration < pressureIterations; iteration++)
                for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
                {
                    int i = Index(x, y, z);
                    // 跳过没有液体的格子。
                    if (!fluid[i]) continue;
                    float sum = 0; int diagonal = 0;
                    // 检查共用一个面的六个相邻格子。
                    for (int a = 0; a < 3; a++) for (int sign = -1; sign <= 1; sign += 2)
                    {
                        int xx = x + (a == 0 ? sign : 0), yy = y + (a == 1 ? sign : 0), zz = z + (a == 2 ? sign : 0);
                        if (!Inside(xx, yy, zz)) continue;
                        diagonal++; sum += pressure[Index(xx, yy, zz)];
                    }
                    // 根据相邻格子的压力和当前散度更新压力。
                    if (diagonal > 0) pressure[i] = (sum - divergence[i] * spacing * spacing / dt) / diagonal;
                }
            for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
                for (int a = 0; a < 3; a++)
                {
                    int xx = x - (a == 0 ? 1 : 0), yy = y - (a == 1 ? 1 : 0), zz = z - (a == 2 ? 1 : 0);
                    if (!Inside(xx, yy, zz)) continue;
                    int i = Index(x, y, z), other = Index(xx, yy, zz);
                    // 用两侧的压力差修正格子面上的流速。
                    if (fluid[i] || fluid[other]) velocity[a][i] -= dt * (pressure[i] - pressure[other]) / spacing;
                }
            // 修正速度后再次检查边界。
            SetDomainBoundary();
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i]; Vector3 before = p.position;
                for (int a = 0; a < 3; a++)
                {
                    // 读取当前网格速度作为 PIC 的结果。
                    float pic = Transfer(velocity[a], null, p.position, a, false);
                    // 读取旧速度来计算 FLIP 所需的速度变化量。
                    float old = Transfer(oldVelocity[a], null, p.position, a, false);
                    // 按比例混合 PIC 和 FLIP 算出的速度。
                    p.velocity[a] = Mathf.Lerp(pic, p.velocity[a] + pic - old, flipRatio);
                }
                // 根据新速度移动粒子。
                p.position += p.velocity * dt;
                for (int a = 0; a < 3; a++)
                {
                    // 将粒子位置限制在网格内。
                    float clamped = Mathf.Clamp(p.position[a], origin[a] + spacing * 1.01f, origin[a] + spacing * (resolution - 1.01f));
                    // 碰到边界时将撞向边界的速度分量清零。
                    if (clamped != p.position[a]) p.velocity[a] = 0;
                    p.position[a] = clamped;
                }
                particles[i] = p;
                // 把粒子移动前后的位置交给外部脚本检查碰撞。
                boundaryCallback?.Invoke(i, before, p.position);
            }
        }

        private void SetDomainBoundary()
        {
            for (int z = 0; z < resolution; z++) for (int y = 0; y < resolution; y++) for (int x = 0; x < resolution; x++)
            {
                int i = Index(x, y, z);
                // 分别阻止粒子沿三个方向穿过边界。
                if (x <= 1 || x >= resolution - 1) velocity[0][i] = 0;
                if (y <= 1 || y >= resolution - 1) velocity[1][i] = 0;
                if (z <= 1 || z >= resolution - 1) velocity[2][i] = 0;
            }
        }
    }
}
