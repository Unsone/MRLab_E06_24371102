using System.Collections;
using UnityEngine;

namespace MRLab
{
    public sealed class ElephantToothpasteExperiment : MonoBehaviour
    {
        public LabItem[] reagents;
        public Transform pourTarget;
        public Transform liquid;
        public Renderer liquidRenderer;
        public Transform foam;
        public ParticleSystem bubbles;
        public LineRenderer stream;
        public FlipPourRuntime flipPour;
        public LightweightPour lightweightPour;
        public ExperimentSession Session { get; private set; }
        public LabItem Selected { get; private set; }
        public string HoverName { get; set; }
        public ViscousFoam FoamEffect { get; private set; }
        private Vector3[] initialPositions;
        private Quaternion[] initialRotations;
        private MaterialPropertyBlock liquidProperties;
        private Vector3 pickupPosition;
        private Quaternion pickupRotation;
        private Vector3[] liquidScales, liquidPositions;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Session = new ExperimentSession();
            FoamEffect = foam.GetComponent<ViscousFoam>();
            initialPositions = new Vector3[reagents.Length];
            initialRotations = new Quaternion[reagents.Length];
            liquidScales = new Vector3[reagents.Length];
            liquidPositions = new Vector3[reagents.Length];
            for (int i = 0; i < reagents.Length; i++)
            {
                initialPositions[i] = reagents[i].transform.localPosition;
                initialRotations[i] = reagents[i].transform.localRotation;
                var contents = reagents[i].transform.Find("ReagentLiquid");
                if (contents) { liquidScales[i] = contents.localScale; liquidPositions[i] = contents.localPosition; }
            }
            liquidProperties = new MaterialPropertyBlock();
            ResetExperiment();
        }

        private void FixedUpdate()
        {
            // Keep chemical production on the same clock as the material simulation.
            Session.Tick(Time.fixedDeltaTime);
            FoamEffect.SetProduction(Session.FoamAmount, Session.Has(Reagent.Color),
                Session.IsProducingGas && Session.Has(Reagent.Soap));
            bool gasVisible = Session.IsProducingGas && !Session.Has(Reagent.Soap);
            if (gasVisible)
            {
                var emission = bubbles.emission;
                emission.rateOverTime = 10 + 80 * Session.RemainingPeroxide;
                if (!bubbles.isPlaying) bubbles.Play();
            }
            else if (bubbles.isPlaying) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void Select(LabItem item)
        {
            if (!item) return;
            if (item.isVessel) { AddSelected(); return; }
            if (Session.IsAdding) { Session.SetMessage("正在倾倒，请稍候。"); return; }
            if (Selected && Selected != item) { Session.SetMessage("请先放下手中的烧杯，再拿另一只。"); return; }
            if (Selected == item) return;
            pickupPosition = item.transform.position; pickupRotation = item.transform.rotation;
            Selected = item;
            Selected.SetSelected(true);
            Session.SetMessage("已选中" + item.DisplayName + "，点击中央反应容器添加。");
        }

        public void CancelSelection()
        {
            if (Session.IsAdding) return;
            if (Selected) { Selected.transform.SetPositionAndRotation(pickupPosition, pickupRotation); Selected.SetSelected(false); }
            Selected = null;
            Session.SetMessage("已取消选择。点击烧杯重新拿起。");
        }

        public bool PlaceSelected(Vector3 position)
        {
            if (!Selected || Session.IsAdding) return false;
            Selected.transform.SetPositionAndRotation(position, pickupRotation);
            Selected.SetSelected(false); Selected = null;
            Session.SetMessage("烧杯已放下，可以拿起其他试剂。");
            return true;
        }

        public void AddSelected()
        {
            if (!Selected) { Session.SetMessage("请先点击一个试剂烧杯，或按数字键 1—4 选择。"); return; }
            if (Session.TryAdd(Selected.reagent)) StartCoroutine(Pour(Selected));
        }

        // Direct manipulation uses the same chemistry without the PC pickup/pour animation.
        public bool AddByDirectPour(LabItem item)
        {
            if (!item || item.isVessel || !Session.TryAdd(item.reagent)) return false;
            Session.CommitAddition();
            var contents = item.transform.Find("ReagentLiquid");
            if (contents) contents.gameObject.SetActive(false);
            Session.FinishAddition();
            UpdateLiquid();
            return true;
        }

        public void PreviewDirectPour(float fraction)
        {
            liquid.gameObject.SetActive(true);
            float height = .022f + (Session.Step + Mathf.Clamp(fraction, 0, reagents.Length)) * .008f;
            liquid.localPosition = new Vector3(0, height, 0);
            liquid.localScale = new Vector3(.14f, height, .14f);
        }

        private IEnumerator Pour(LabItem item)
        {
            var sourcePosition = item.transform.position;
            var sourceRotation = item.transform.rotation;
            // The spout is the anchor: replacing a mesh does not change the pouring destination.
            var rotation = Quaternion.Euler(0, 0, -65);
            var spoutOffset = Quaternion.Inverse(sourceRotation) * (item.pourSpout.position - sourcePosition);
            var destination = pourTarget.position + Vector3.up * .15f - rotation * spoutOffset;
            yield return MoveItem(item.transform, sourcePosition, destination, sourceRotation, rotation, .55f);
            if (flipPour)
            {
                var sourceLiquid = item.transform.Find("ReagentLiquid");
                if (sourceLiquid) sourceLiquid.gameObject.SetActive(false);
                liquid.gameObject.SetActive(false);
                flipPour.Begin(item, pourTarget.parent);
                Session.CommitAddition();
                yield return new WaitForSeconds(3f);
                yield return MoveItem(item.transform, destination, sourcePosition, rotation, sourceRotation, .45f);
                Session.FinishAddition();
                yield break;
            }
            stream.enabled = !lightweightPour;
            if (lightweightPour) lightweightPour.Begin(item.pourSpout, pourTarget);
            var contents = item.transform.Find("ReagentLiquid");
            Vector3 fullScale = contents ? contents.localScale : Vector3.one;
            Vector3 fullPosition = contents ? contents.localPosition : Vector3.zero;
            float previousHeight = liquid.localScale.y;
            Session.CommitAddition();
            UpdateLiquid();
            float targetHeight = liquid.localScale.y;
            const float duration = 1.4f;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
            {
                float fraction = Mathf.Clamp01(elapsed / duration);
                if (contents)
                {
                    contents.localScale = new Vector3(fullScale.x, fullScale.y * (1 - fraction), fullScale.z);
                    contents.localPosition = fullPosition - Vector3.up * fullScale.y * fraction;
                }
                float height = Mathf.Lerp(previousHeight, targetHeight, fraction);
                liquid.localScale = new Vector3(.14f, height, .14f);
                liquid.localPosition = new Vector3(0, height, 0);
                if (!lightweightPour) DrawGravityStream(item.pourSpout.position, pourTarget.position - Vector3.up * .06f, fraction);
                yield return null;
            }
            if (contents) contents.gameObject.SetActive(false);
            UpdateLiquid();
            stream.enabled = false;
            stream.positionCount = 2;
            yield return MoveItem(item.transform, destination, sourcePosition, rotation, sourceRotation, .45f);
            Session.FinishAddition();
            Session.SetMessage("已倒入试剂，空烧杯仍在手中；点击空闲台面放下。");
            UpdateLiquid();
        }

        // Lightweight ballistic visual, not a pressure-projected FLIP liquid solver.
        private void DrawGravityStream(Vector3 start, Vector3 end, float progress)
        {
            const int samples = 24;
            float travelTime = Mathf.Sqrt(2 * Mathf.Max(.02f, start.y - end.y) / 9.81f);
            Vector3 velocity = (end - start - .5f * Physics.gravity * travelTime * travelTime) / travelTime;
            stream.positionCount = samples;
            stream.startWidth = .009f * Mathf.Sqrt(Mathf.Clamp01((1 - progress) * 4));
            stream.endWidth = stream.startWidth * .65f;
            for (int i = 0; i < samples; i++)
            {
                float time = travelTime * i / (samples - 1);
                stream.SetPosition(i, start + velocity * time + .5f * Physics.gravity * time * time);
            }
        }

        private static IEnumerator MoveItem(Transform item, Vector3 from, Vector3 to, Quaternion a, Quaternion b, float duration)
        {
            for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0, 1, elapsed / duration);
                item.SetPositionAndRotation(Vector3.Lerp(from, to, t), Quaternion.Slerp(a, b, t));
                yield return null;
            }
            item.SetPositionAndRotation(to, b);
        }

        private void UpdateLiquid()
        {
            liquid.gameObject.SetActive(Session.Step > 0);
            float height = .022f + Session.Step * .008f;
            liquid.localPosition = new Vector3(0, height, 0);
            liquid.localScale = new Vector3(.14f, height, .14f);
            liquidProperties.SetColor("_BaseColor", Session.Has(Reagent.Color) ? new Color(.12f, .65f, .6f) : new Color(.8f, .88f, .87f));
            liquidRenderer.SetPropertyBlock(liquidProperties);
        }

        public void ResetExperiment()
        {
            StopAllCoroutines();
            if (flipPour) flipPour.Clear();
            if (lightweightPour) lightweightPour.Clear();
            Selected = null;
            HoverName = "";
            for (int i = 0; i < reagents.Length; i++)
            {
                reagents[i].transform.localPosition = initialPositions[i];
                reagents[i].transform.localRotation = initialRotations[i];
                reagents[i].SetSelected(false);
                var contents = reagents[i].transform.Find("ReagentLiquid");
                if (contents)
                {
                    contents.gameObject.SetActive(true);
                    contents.localScale = liquidScales[i];
                    contents.localPosition = liquidPositions[i];
                    if (contents.TryGetComponent<LiquidSurfaceMotion>(out var surface)) surface.SetFillFraction(1);
                }
            }
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foam.gameObject.SetActive(true);
            foam.localScale = Vector3.one;
            FoamEffect.ResetFoam();
            stream.enabled = false;
            stream.positionCount = 2;
            stream.startWidth = .008f;
            stream.endWidth = .006f;
            Session.Reset();
            UpdateLiquid();
        }
    }
}
