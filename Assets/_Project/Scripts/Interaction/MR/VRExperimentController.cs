using System.Linq;
using TMPro;
using UnityEngine;

namespace MRLab
{
    [DefaultExecutionOrder(150)]
    public sealed class VRExperimentController : MonoBehaviour
    {
        public ElephantToothpasteExperiment experiment;
        public Transform table;
        public VRLabItem[] items;
        public TMP_Text status;
        public TMP_Text instructions;
        public Transform vessel;
        public float pourAngle = 55f;
        public float mouthRadius = .065f;
        public float maximumPourHeight = .25f;
        public float requiredPourSeconds = 1.6f;
        public bool TableLocked { get; private set; }
        public Oculus.Interaction.Grabbable tableGrip, panelGrip;
        public GameObject confirmButton, repositionButton, resetButton;
        private VRLabItem pouring;
        private float nextPress;
        public bool AcceptPress()
        {
            if (Time.unscaledTime < nextPress || (panelGrip && panelGrip.SelectingPointsCount > 0)) return false;
            nextPress = Time.unscaledTime + .4f;
            return true;
        }

        public void ConfirmPosition()
        {
            if (TableLocked) return;
            if (tableGrip && tableGrip.SelectingPointsCount > 0)
            {
                instructions.text = "请先松开桌边把手，再确认位置。";
                return;
            }
            SetPhase(true);
        }

        private void SetPhase(bool locked)
        {
            TableLocked = locked;
            if (tableGrip) tableGrip.gameObject.SetActive(!locked);
            if (confirmButton) confirmButton.SetActive(!locked);
            if (resetButton) resetButton.SetActive(locked);
            if (repositionButton) repositionButton.SetActive(locked);
            SetItemsEnabled(locked);
            instructions.text = locked
                ? "拿起试剂杯，对准瓶口倾斜。扶正停流，倒完回手。\n空杯放稳后自动脱手。\n重置保留台位，重新定位会清空实验。"
                : "抓住右侧青色把手移动整张实验台。\n松手后触按「确认位置」开始实验。\n面板下方把手可单独移动面板。";
        }

        public void Reposition()
        {
            if (!TableLocked) return;
            if (items.Any(i => i.Held)) { instructions.text = "请先放下器材，再重新定位。"; return; }
            ResetLab();
            SetPhase(false);
        }
        private readonly System.Collections.Generic.Dictionary<VRLabItem, float> poured = new System.Collections.Generic.Dictionary<VRLabItem, float>();
        public BoxCollider Tabletop { get; private set; }
        private Vector3 foamOffset, bubblesOffset;
        private float nextUiUpdate;

        private void Start()
        {
            Application.targetFrameRate = 72;
            foamOffset = vessel.InverseTransformPoint(experiment.foam.position);
            bubblesOffset = vessel.InverseTransformPoint(experiment.bubbles.transform.position);
            ConfigureTableSupport();
            SetPhase(!tableGrip);
        }

        public void ConfigureTableSupport()
        {
            var top = table.Find("LabBench/Top");
            if (!top) throw new System.InvalidOperationException("VR tabletop mesh missing");
            Tabletop = top.GetComponent<BoxCollider>();
            if (!Tabletop) Tabletop = top.gameObject.AddComponent<BoxCollider>();
            Tabletop.center = Vector3.zero;
            Tabletop.size = Vector3.one;
            Tabletop.enabled = true;
            Tabletop.isTrigger = false;
            var foam = experiment.foam.GetComponent<ViscousFoam>();
            foam.supportTable = Tabletop;
            foreach (var item in items)
                foreach (var collider in item.GetComponents<Collider>())
                    Physics.IgnoreCollision(collider, Tabletop, false);
        }

        public void QuitApplication()
        {
            CancelPour();
            Application.Quit();
        }

        public void ResetLab()
        {
            if (!TableLocked) return;
            if (items.Any(i => i.Held)) { instructions.text = "请先松开手中的器材，再重置实验。"; return; }
            CancelPour();
            poured.Clear();
            experiment.ResetExperiment();
            foreach (var item in items) item.Restore();
            instructions.text = "实验已重置，可重新拿杯倾倒。触按「退出程序」退出。";
        }

        private void SetItemsEnabled(bool value)
        {
            foreach (var item in items)
            {
                item.SetTableLocked(value);
                Debug.Log("VR_GRAB " + item.name + " enabled=" + value + " colliders=" + item.GetComponentsInChildren<Collider>().Length);
            }
            Physics.SyncTransforms();
        }

        public static bool IsPourAligned(Vector3 spout, Vector3 target, Vector3 cupUp,
            float angle, float radius, float height)
        {
            var difference = spout - target;
            return Vector3.Angle(cupUp, Vector3.up) >= angle && difference.y >= .005f &&
                difference.y <= height && new Vector2(difference.x, difference.z).sqrMagnitude <= radius * radius;
        }

        private void LateUpdate()
        {
            // The reaction effects follow a moved flask, rather than staying at the old PC origin.
            experiment.foam.position = vessel.TransformPoint(foamOffset);
            experiment.foam.rotation = Quaternion.Euler(0, table.eulerAngles.y, 0);
            experiment.bubbles.transform.position = vessel.TransformPoint(bubblesOffset);
            if (TableLocked) UpdatePour();
            if (Time.unscaledTime >= nextUiUpdate)
            {
                nextUiUpdate = Time.unscaledTime + .15f;
                status.text = "大象牙膏 · VR 实验\n" + (TableLocked ? "已锁定 · 拿杯倾倒" : "定位中 · 松手后确认位置") +
                    "\n已加入：" + experiment.Session.Step + " / 4\n" + (TableLocked ? experiment.Session.Message : "整台移动中可调整高度与距离");
            }
        }

        private void UpdatePour()
        {
            VRLabItem candidate = null;
            // Keep the receiver approximately upright; a sideways flask must not accept liquid.
            if (pouring && pouring.Held && pouring.AssistedPour && Vector3.Angle(vessel.up, Vector3.up) < 25f)
                candidate = pouring;
            else if (!pouring && Vector3.Angle(vessel.up, Vector3.up) < 25f)
                foreach (var item in items)
                    if (!item.item.isVessel && item.Held && !item.ReturningToHand && !experiment.Session.Has(item.item.reagent) &&
                        IsPourAligned(item.item.pourSpout.position, experiment.pourTarget.position,
                            item.transform.up, pourAngle, mouthRadius, maximumPourHeight))
                    { candidate = item; break; }
            if (!candidate) { CancelPour(); return; }
            if (candidate != pouring)
            {
                CancelPour();
                pouring = candidate;
                candidate.BeginAssistedPour(experiment.pourTarget);
                if (experiment.lightweightPour) experiment.lightweightPour.Begin(candidate.item.pourSpout, experiment.pourTarget);
            }
            var contents = candidate.transform.Find("ReagentLiquid");
            var surface = contents ? contents.GetComponent<LiquidSurfaceMotion>() : null;
            float rate = surface ? surface.OutflowRate() : 0;
            if (rate <= 0)
            {
                if (experiment.lightweightPour) experiment.lightweightPour.Clear();
                return;
            }
            poured.TryGetValue(candidate, out float fraction);
            fraction = Mathf.Clamp01(fraction + rate * Time.deltaTime / Mathf.Max(.1f, requiredPourSeconds));
            poured[candidate] = fraction;
            if (surface)
                surface.SetFillFraction(1 - fraction);
            float partialTotal = 0;
            foreach (var entry in poured)
                if (!experiment.Session.Has(entry.Key.item.reagent)) partialTotal += entry.Value;
            experiment.PreviewDirectPour(partialTotal);
            if (experiment.lightweightPour)
            {
                var receiver = experiment.liquid.GetComponent<MeshFilter>();
                float top = receiver ? receiver.sharedMesh.bounds.max.y : 1;
                Vector3 end = experiment.liquid.TransformPoint(new Vector3(0, top, 0)) - Vector3.up * .003f;
                experiment.lightweightPour.SetLiquidEndpoints(surface.OutletPosition + Vector3.up * .001f, end, rate * Mathf.Clamp01((1 - fraction) * 12));
            }
            if (fraction >= 1)
            {
                experiment.AddByDirectPour(candidate.item);
                CancelPour();
                experiment.PreviewDirectPour(Mathf.Max(0, partialTotal - fraction));
            }
        }

        private void CancelPour()
        {
            if (pouring && experiment.lightweightPour) experiment.lightweightPour.Clear();
            if (pouring) pouring.ReturnToHand();
            pouring = null;

            experiment.stream.enabled = false;
        }
    }
}
