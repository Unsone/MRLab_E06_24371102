using System.Collections.Generic;
using UnityEngine;

namespace MRLab
{
    // Runtime FLIP volume with analytic hollow vessel collisions and an implicit
    // particle-density surface. All simulation coordinates are world metres.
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
        private readonly Dictionary<Vector3Int, float> density = new Dictionary<Vector3Int, float>();
        private readonly HashSet<Vector3Int> cells = new HashSet<Vector3Int>();
        private static readonly Vector3Int[] Corners = { new Vector3Int(0,0,0), new Vector3Int(1,0,0), new Vector3Int(1,1,0), new Vector3Int(0,1,0), new Vector3Int(0,0,1), new Vector3Int(1,0,1), new Vector3Int(1,1,1), new Vector3Int(0,1,1) };
        private static readonly int[,] Tets = { {0,5,1,6}, {0,1,2,6}, {0,2,3,6}, {0,3,7,6}, {0,7,4,6}, {0,4,5,6} };
        private readonly Vector3[] points = new Vector3[8];
        private readonly float[] values = new float[8];
        private readonly Vector3[] cuts = new Vector3[4];

        public void Begin(LabItem source, Transform receiver)
        {
            var retained = new List<FlipSolver.Particle>();
            if (solver != null)
                foreach (var p in solver.particles)
                {
                    var local = receiver.InverseTransformPoint(p.position);
                    if (local.y >= 0 && local.y < .3f && new Vector2(local.x,local.z).magnitude < .08f) retained.Add(p);
                }
            Clear();
            cup = source.transform; flask = receiver;
            cupHeight = Mathf.Max(.06f, source.pourSpout.localPosition.y);
            cupRadius = Mathf.Clamp(cupHeight * .42f, .025f, .055f);
            const float dx = .016f;
            Vector3 centre = (cup.position + flask.position) * .5f;
            solver = new FlipSolver(48, dx, centre - new Vector3(.384f, .18f, .384f));
            solver.pressureIterations = 25;
            solver.particles.AddRange(retained);
            // Finite initial liquid, no continuous emitter or precomputed trajectory.
            float step = dx * .65f;
            for (float y = .012f; y < cupHeight * .52f; y += step)
                for (float z = -cupRadius + .006f; z < cupRadius - .006f; z += step)
                    for (float x = -cupRadius + .006f; x < cupRadius - .006f; x += step)
                        if (x*x + z*z < (cupRadius-.006f)*(cupRadius-.006f))
                            solver.particles.Add(new FlipSolver.Particle { position = cup.TransformPoint(new Vector3(x,y,z)) });
            var go = new GameObject("FLIP reconstructed liquid");
            go.transform.SetParent(transform, false);
            filter = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic(); filter.sharedMesh = mesh;
            Running = true;
            BuildSurface();
        }

        public void Clear()
        {
            Running = false;
            if (filter) Destroy(filter.gameObject);
            if (mesh) Destroy(mesh);
            solver = null;
        }

        private void OnDestroy() { Clear(); }

        private System.Collections.IEnumerator Start()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--flip-verify") < 0) yield break;
            Application.runInBackground = true;
            var experiment = GetComponent<ElephantToothpasteExperiment>();
            yield return null;
            experiment.Select(experiment.reagents[1]); experiment.AddSelected();
            yield return new WaitForSeconds(.85f);
            string directory = System.IO.Path.Combine(Application.dataPath,"..","Verification");
            System.IO.Directory.CreateDirectory(directory);
            var camera = Camera.main;
            camera.transform.position = new Vector3(.25f,1.5f,-.5f);
            camera.transform.LookAt(experiment.pourTarget.position - Vector3.up*.04f);
            var target = new RenderTexture(1280,720,24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var capture = new Texture2D(1280,720,TextureFormat.RGB24,false);
            capture.ReadPixels(new Rect(0,0,1280,720),0,0); capture.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,"FLIP_Pour.png"),capture.EncodeToPNG());
            camera.targetTexture = null; RenderTexture.active = null;
            Destroy(target); Destroy(capture);
            yield return new WaitForSeconds(3);
            bool finite = solver != null && mesh && mesh.vertexCount > 0;
            if (solver != null) foreach(var p in solver.particles) finite &= !float.IsNaN(p.position.x) && !float.IsInfinity(p.position.y);
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory,"FLIP_Result.txt"), "finite_mesh="+finite+" particles="+(solver?.particles.Count ?? 0)+" vertices="+(mesh ? mesh.vertexCount : 0));
            experiment.ResetExperiment();
            yield return null;
            Application.Quit(finite && !Running ? 0 : 1);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            // Substeps limit gravity displacement and collision tunnelling.
            for (int step = 0; step < 3; step++) solver.Step(Time.fixedDeltaTime / 3, Collide);
        }

        private void LateUpdate()
        {
            if (Running && Time.time >= nextSurface) { nextSurface = Time.time + .06f; BuildSurface(); }
        }

        private void Collide(int index, Vector3 previous, Vector3 current)
        {
            var particle = solver.particles[index];
            ConstrainVessel(cup, cupRadius, cupHeight, false, previous, ref particle);
            ConstrainVessel(flask, .075f, .30f, true, previous, ref particle);
            float table = flask.position.y;
            if (particle.position.y < table + .003f) { particle.position.y = table + .003f; particle.velocity.y = Mathf.Max(0, particle.velocity.y); }
            solver.particles[index] = particle;
        }

        private static void ConstrainVessel(Transform vessel, float radius, float height, bool tapered,
            Vector3 previous, ref FlipSolver.Particle particle)
        {
            Vector3 old = vessel.InverseTransformPoint(previous);
            Vector3 p = vessel.InverseTransformPoint(particle.position);
            float r = tapered ? Mathf.Lerp(radius, .021f, Mathf.Clamp01((p.y-.04f)/(height-.10f))) : radius;
            // Only particles crossing the interior shell are constrained; the mouth stays open.
            float oldR = tapered ? Mathf.Lerp(radius, .021f, Mathf.Clamp01((old.y-.04f)/(height-.10f))) : radius;
            if (old.y > height || old.y < 0 || new Vector2(old.x, old.z).magnitude > oldR + .008f) return;
            if (p.y > height) return;
            Vector3 v = vessel.InverseTransformDirection(particle.velocity);
            if (p.y < .006f) { p.y = .006f; v.y = Mathf.Max(0, v.y); }
            float radial = new Vector2(p.x,p.z).magnitude;
            if (radial > r - .003f)
            {
                Vector3 normal = new Vector3(p.x,0,p.z).normalized;
                p.x = normal.x * (r-.003f); p.z = normal.z * (r-.003f);
                v -= normal * Mathf.Max(0, Vector3.Dot(v,normal));
            }
            particle.position = vessel.TransformPoint(p);
            particle.velocity = vessel.TransformDirection(v);
        }

        private void BuildSurface()
        {
            const float h = .008f;
            density.Clear(); cells.Clear(); vertices.Clear(); indices.Clear();
            foreach (var particle in solver.particles)
            {
                Vector3 q = particle.position / h;
                var c = new Vector3Int(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y), Mathf.FloorToInt(q.z));
                for (int z=-1; z<=2; z++) for (int y=-1; y<=2; y++) for (int x=-1; x<=2; x++)
                {
                    var node = c + new Vector3Int(x,y,z);
                    float d = ((Vector3)node-q).sqrMagnitude;
                    if (d >= 2.25f) continue;
                    density.TryGetValue(node, out float value);
                    density[node] = value + Mathf.Pow(1-d/2.25f,3);
                    foreach (var corner in Corners) cells.Add(node-corner);
                }
            }
            foreach (var cell in cells)
            {
                for(int i=0;i<8;i++) { var node=cell+Corners[i]; points[i]=(Vector3)node*h; density.TryGetValue(node,out values[i]); }
                for(int t=0;t<6;t++)
                {
                    int count=0;
                    for(int a=0;a<4;a++) for(int b=a+1;b<4;b++)
                    {
                        int ia=Tets[t,a], ib=Tets[t,b];
                        if ((values[ia]>.45f)==(values[ib]>.45f)) continue;
                        cuts[count++]=Vector3.Lerp(points[ia],points[ib],(.45f-values[ia])/(values[ib]-values[ia]));
                    }
                    if(count<3) continue;
                    // Sort four edge intersections into a convex quad around their centre.
                    if(count==4)
                    {
                        Vector3 centre=(cuts[0]+cuts[1]+cuts[2]+cuts[3])*.25f;
                        Vector3 normal=Vector3.Cross(cuts[1]-cuts[0],cuts[2]-cuts[0]).normalized;
                        Vector3 axis=(cuts[0]-centre).normalized, side=Vector3.Cross(normal,axis);
                        System.Array.Sort(cuts,0,4,Comparer<Vector3>.Create((a,b)=>Mathf.Atan2(Vector3.Dot(a-centre,side),Vector3.Dot(a-centre,axis)).CompareTo(Mathf.Atan2(Vector3.Dot(b-centre,side),Vector3.Dot(b-centre,axis)))));
                    }
                    int first=vertices.Count;
                    for(int i=0;i<count;i++) vertices.Add(transform.InverseTransformPoint(cuts[i]));
                    indices.Add(first);indices.Add(first+1);indices.Add(first+2);
                    if(count==4){indices.Add(first);indices.Add(first+2);indices.Add(first+3);}
                }
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
    }
}
