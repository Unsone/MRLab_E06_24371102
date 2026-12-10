using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // MAC-grid PIC/FLIP core. Rendering and moving-vessel boundaries belong to adapters.
    // This class alone is not a finished liquid simulation or a replacement for Mantaflow.
    public sealed class FlipSolver
    {
        public struct Particle { public Vector3 position, velocity; }
        public readonly List<Particle> particles = new List<Particle>();
        public readonly int resolution;
        public readonly float spacing;
        public Vector3 origin;
        public float flipRatio = .95f;
        public int pressureIterations = 60;
        private readonly float[][] velocity, oldVelocity, weights;
        private readonly float[] pressure, divergence;
        private readonly bool[] fluid;
        private readonly Vector3[] offsets = { new Vector3(0, .5f, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, .5f, 0) };

        public FlipSolver(int resolution, float spacing, Vector3 origin)
        {
            if (resolution < 4 || spacing <= 0) throw new ArgumentOutOfRangeException();
            this.resolution = resolution; this.spacing = spacing; this.origin = origin;
            int count = resolution * resolution * resolution;
            velocity = new float[3][]; oldVelocity = new float[3][]; weights = new float[3][];
            for (int a = 0; a < 3; a++) { velocity[a] = new float[count]; oldVelocity[a] = new float[count]; weights[a] = new float[count]; }
            pressure = new float[count]; divergence = new float[count]; fluid = new bool[count];
        }

        private int Index(int x, int y, int z) => (z * resolution + y) * resolution + x;
        private bool Inside(int x, int y, int z) => x > 0 && y > 0 && z > 0 && x < resolution - 1 && y < resolution - 1 && z < resolution - 1;

        // Trilinear gather/scatter uses the same staggered lattice for each component.
        private float Transfer(float[] field, float[] mass, Vector3 position, int axis, bool scatter, float value = 0)
        {
            Vector3 grid = (position - origin) / spacing - offsets[axis];
            int x = Mathf.FloorToInt(grid.x), y = Mathf.FloorToInt(grid.y), z = Mathf.FloorToInt(grid.z);
            Vector3 f = grid - new Vector3(x, y, z);
            float result = 0;
            for (int k = 0; k < 2; k++) for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++)
            {
                int xx = Mathf.Clamp(x + i, 0, resolution - 1), yy = Mathf.Clamp(y + j, 0, resolution - 1), zz = Mathf.Clamp(z + k, 0, resolution - 1);
                float w = (i == 0 ? 1 - f.x : f.x) * (j == 0 ? 1 - f.y : f.y) * (k == 0 ? 1 - f.z : f.z);
                int index = Index(xx, yy, zz);
                if (scatter) { field[index] += value * w; mass[index] += w; }
                else result += field[index] * w;
            }
            return result;
        }

        public void Step(float dt, Action<int, Vector3, Vector3> boundaryCallback = null)
        {
            if (dt <= 0 || !float.IsFinite(dt)) throw new ArgumentOutOfRangeException(nameof(dt));
            Array.Clear(fluid, 0, fluid.Length); Array.Clear(pressure, 0, pressure.Length);
            for (int a = 0; a < 3; a++) { Array.Clear(velocity[a], 0, fluid.Length); Array.Clear(weights[a], 0, fluid.Length); }
            foreach (var p in particles)
            {
                Vector3 c = (p.position - origin) / spacing;
                int x = Mathf.FloorToInt(c.x), y = Mathf.FloorToInt(c.y), z = Mathf.FloorToInt(c.z);
                if (Inside(x, y, z)) fluid[Index(x, y, z)] = true;
                for (int a = 0; a < 3; a++) Transfer(velocity[a], weights[a], p.position, a, true, p.velocity[a]);
            }
            for (int a = 0; a < 3; a++)
                for (int i = 0; i < fluid.Length; i++)
                {
                    if (weights[a][i] > 0) velocity[a][i] /= weights[a][i];
                    oldVelocity[a][i] = velocity[a][i];
                    if (weights[a][i] > 0) velocity[a][i] += Physics.gravity[a] * dt;
                }
            SetDomainBoundary();
            for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
            {
                int i = Index(x, y, z);
                divergence[i] = (velocity[0][Index(x + 1, y, z)] - velocity[0][i] + velocity[1][Index(x, y + 1, z)] - velocity[1][i] + velocity[2][Index(x, y, z + 1)] - velocity[2][i]) / spacing;
            }
            for (int iteration = 0; iteration < pressureIterations; iteration++)
                for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
                {
                    int i = Index(x, y, z);
                    if (!fluid[i]) continue;
                    float sum = 0; int diagonal = 0;
                    for (int a = 0; a < 3; a++) for (int sign = -1; sign <= 1; sign += 2)
                    {
                        int xx = x + (a == 0 ? sign : 0), yy = y + (a == 1 ? sign : 0), zz = z + (a == 2 ? sign : 0);
                        if (!Inside(xx, yy, zz)) continue;
                        diagonal++; sum += pressure[Index(xx, yy, zz)];
                    }
                    if (diagonal > 0) pressure[i] = (sum - divergence[i] * spacing * spacing / dt) / diagonal;
                }
            for (int z = 1; z < resolution - 1; z++) for (int y = 1; y < resolution - 1; y++) for (int x = 1; x < resolution - 1; x++)
                for (int a = 0; a < 3; a++)
                {
                    int xx = x - (a == 0 ? 1 : 0), yy = y - (a == 1 ? 1 : 0), zz = z - (a == 2 ? 1 : 0);
                    if (!Inside(xx, yy, zz)) continue;
                    int i = Index(x, y, z), other = Index(xx, yy, zz);
                    if (fluid[i] || fluid[other]) velocity[a][i] -= dt * (pressure[i] - pressure[other]) / spacing;
                }
            SetDomainBoundary();
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i]; Vector3 before = p.position;
                for (int a = 0; a < 3; a++)
                {
                    float pic = Transfer(velocity[a], null, p.position, a, false);
                    float old = Transfer(oldVelocity[a], null, p.position, a, false);
                    p.velocity[a] = Mathf.Lerp(pic, p.velocity[a] + pic - old, flipRatio);
                }
                p.position += p.velocity * dt;
                for (int a = 0; a < 3; a++)
                {
                    float clamped = Mathf.Clamp(p.position[a], origin[a] + spacing * 1.01f, origin[a] + spacing * (resolution - 1.01f));
                    if (clamped != p.position[a]) p.velocity[a] = 0;
                    p.position[a] = clamped;
                }
                particles[i] = p;
                boundaryCallback?.Invoke(i, before, p.position);
            }
        }

        private void SetDomainBoundary()
        {
            for (int z = 0; z < resolution; z++) for (int y = 0; y < resolution; y++) for (int x = 0; x < resolution; x++)
            {
                int i = Index(x, y, z);
                if (x <= 1 || x >= resolution - 1) velocity[0][i] = 0;
                if (y <= 1 || y >= resolution - 1) velocity[1][i] = 0;
                if (z <= 1 || z >= resolution - 1) velocity[2][i] = 0;
            }
        }
    }
}
