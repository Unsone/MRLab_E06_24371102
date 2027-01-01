using System.Linq;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace MRLab
{
    [DefaultExecutionOrder(100)]
    public sealed class VRLabItem : MonoBehaviour, ITransformer
    {
        public LabItem item;
        public Grabbable grabbable;
        public HandGrabInteractable handGrab;
        private HandGrabInteractable rightGrab;
        public Rigidbody body;
        public VRExperimentController controller;
        public bool Held => grabbable && grabbable.SelectingPointsCount > 0;
        private Vector3 home;
        private Quaternion homeRotation;
        private bool wasHeld;
        private float fallenTime;

        public bool AssistedPour { get; private set; }
        public bool ReturningToHand { get; private set; }
        private IGrabbable grabSource;
        private Vector3 gripOffset, spoutOffset;
        private Quaternion gripRotation;
        private Pose handTarget, returnStart;
        private Transform pourAxis;
        private Quaternion orbitRotation;
        private float initialAzimuth, azimuth, spoutHeight, returnElapsed;
        private const float ReturnDuration = .3f;

        private void Start()
        {
            // Also upgrades an already saved scene without requiring regeneration.
            if (item.isVessel) return;
            grabbable.InjectOptionalOneGrabTransformer(this);
            Initialize(grabbable);
        }

        public void Initialize(IGrabbable source) { grabSource = source; }

        public void BeginTransform()
        {
            var grip = grabSource.GrabPoints[0];
            gripOffset = Quaternion.Inverse(grip.rotation) * (transform.position - grip.position);
            gripRotation = Quaternion.Inverse(grip.rotation) * transform.rotation;
            handTarget = new Pose(transform.position, transform.rotation);
        }

        public void UpdateTransform()
        {
            if (grabSource.GrabPoints.Count == 0) return;
            var grip = grabSource.GrabPoints[0];
            // Always track the unconstrained hand pose, even while the cup is on the ring.
            handTarget = new Pose(grip.position + grip.rotation * gripOffset, grip.rotation * gripRotation);
            if (!AssistedPour && !ReturningToHand)
                transform.SetPositionAndRotation(handTarget.position, handTarget.rotation);
        }

        public void EndTransform()
        {
            AssistedPour = ReturningToHand = false;
        }

        public void BeginAssistedPour(Transform axis)
        {
            pourAxis = axis;
            spoutOffset = Quaternion.Inverse(transform.rotation) * (item.pourSpout.position - transform.position);
            spoutHeight = Mathf.Clamp(item.pourSpout.position.y - axis.position.y, .035f, .10f);
            Vector3 radial = handTarget.position - axis.position;
            initialAzimuth = azimuth = Mathf.Atan2(radial.x, radial.z) * Mathf.Rad2Deg;
            ReturningToHand = false;
            AssistedPour = true;
            ApplyAssistedPose();
        }

        public void ReturnToHand()
        {
            if (!AssistedPour) return;
            AssistedPour = false;
            ReturningToHand = Held;
            returnStart = new Pose(transform.position, transform.rotation);
            returnElapsed = 0;
        }

        private void ApplyAssistedPose()
        {
            if (!pourAxis) { ReturnToHand(); return; }
            Vector3 radial = handTarget.position - pourAxis.position;
            if (new Vector2(radial.x, radial.z).sqrMagnitude > .0009f)
                azimuth = Mathf.Atan2(radial.x, radial.z) * Mathf.Rad2Deg;
            Quaternion rotation = handTarget.rotation;
            Vector3 mouth = pourAxis.position + Vector3.up * spoutHeight;
            transform.SetPositionAndRotation(mouth - rotation * spoutOffset, rotation);
            var liquid = transform.Find("ReagentLiquid");
            if (liquid && liquid.TryGetComponent<LiquidSurfaceMotion>(out var surface) && surface.Ready)
                transform.position += mouth - surface.OutletPosition;
        }

        private float placementTime;
        private Vector3 previousPosition;
        private bool placementArmed;
        private HandGrabInteractor[] releasedHands;
        private float releaseTime;

        private void CheckTablePlacement()
        {
            if (releasedHands != null)
            {
                bool clear = Time.time - releaseTime > .5f && releasedHands.All(h =>
                    !h || Vector3.Distance(h.GetHandGrabPose().position, transform.position) > .16f);
                if (clear) { EnableGrab(true); releasedHands = null; }
                return;
            }
            var support = controller.Tabletop;
            if (item.isVessel || !Held || !support || AssistedPour || ReturningToHand)
            { placementTime = 0; previousPosition = transform.position; return; }
            var collider = GetComponent<Collider>();
            if (!collider) return;
            var bounds = collider.bounds;
            var desk = support.bounds;
            float gap = bounds.min.y - desk.max.y;
            // Require a real lift first: picking up a cup must not immediately put it down.
            if (gap > .06f) placementArmed = true;
            bool inside = bounds.min.x > desk.min.x + .01f && bounds.max.x < desk.max.x - .01f &&
                bounds.min.z > desk.min.z + .01f && bounds.max.z < desk.max.z - .01f;
            float speed = Vector3.Distance(transform.position, previousPosition) / Mathf.Max(Time.deltaTime, .001f);
            previousPosition = transform.position;
            bool ready = placementArmed && inside && gap >= -.035f && gap <= .025f &&
                Vector3.Angle(transform.up, Vector3.up) < 25f && speed < .18f;
            placementTime = ready ? placementTime + Time.deltaTime : 0;
            if (placementTime < .25f) return;
            Quaternion upright = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            Vector3 position = transform.position;
            transform.rotation = upright;
            Physics.SyncTransforms();
            position.y += desk.max.y - collider.bounds.min.y + .002f;
            // Do not snap onto another vessel occupying the selected position.
            foreach (var other in controller.items)
            {
                if (other == this) continue;
                var otherCollider = other.GetComponent<Collider>();
                if (otherCollider && Physics.ComputePenetration(collider, position, upright,
                    otherCollider, other.transform.position, other.transform.rotation, out _, out _))
                { placementTime = 0; return; }
            }
            releasedHands = rightGrab
                ? handGrab.SelectingInteractors.Concat(rightGrab.SelectingInteractors).Distinct().ToArray()
                : handGrab.SelectingInteractors.ToArray();
            foreach (var hand in releasedHands) hand.ForceRelease();
            EnableGrab(false);
            releaseTime = Time.time;
            AssistedPour = ReturningToHand = false;
            body.isKinematic = true;
            transform.SetPositionAndRotation(position, upright);
            item.SetSelected(false);
            wasHeld = false;
            placementTime = fallenTime = 0;
            placementArmed = false;
        }

        private void Awake()
        {
            home = transform.localPosition;
            homeRotation = transform.localRotation;
            // 旧场景把左右手混成了一组尺寸样本。每只手单独匹配一个握姿。
            if (!handGrab || handGrab.HandGrabPoses.Count == 0) return;
            var poses = handGrab.HandGrabPoses.Where(p => p && p.HandPose != null);
            var left = poses.FirstOrDefault(p => p.HandPose.Handedness == Oculus.Interaction.Input.Handedness.Left);
            var right = poses.FirstOrDefault(p => p.HandPose.Handedness == Oculus.Interaction.Input.Handedness.Right);
            if (!left || !right) return;
            handGrab.InjectOptionalHandGrabPoses(new System.Collections.Generic.List<HandGrabPose> { left });
            var node = new GameObject("RightHandGrip");
            node.SetActive(false);
            node.transform.SetParent(transform, false);
            rightGrab = node.AddComponent<HandGrabInteractable>();
            rightGrab.InjectRigidbody(body);
            rightGrab.InjectOptionalPointableElement(grabbable);
            rightGrab.InjectSupportedGrabTypes(handGrab.SupportedGrabTypes);
            rightGrab.InjectOptionalHandGrabPoses(new System.Collections.Generic.List<HandGrabPose> { right });
            rightGrab.enabled = handGrab.enabled;
            node.SetActive(true);
        }

        private void EnableGrab(bool enabledNow)
        {
            handGrab.enabled = enabledNow;
            if (rightGrab) rightGrab.enabled = enabledNow;
        }

        public void SetTableLocked(bool locked)
        {
            // 确认前后都从桌面局部坐标对齐，避免物理插值把杯子拉回上一帧。
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.useGravity = locked;
            body.detectCollisions = locked;
            transform.SetLocalPositionAndRotation(home, homeRotation);
            body.position = transform.position;
            body.rotation = transform.rotation;
            EnableGrab(locked);
        }

        public void Restore()
        {
            AssistedPour = ReturningToHand = false;
            releasedHands = null;
            EnableGrab(true);
            placementArmed = false;
            placementTime = 0;
            body.isKinematic = true;
            transform.localPosition = home;
            transform.localRotation = homeRotation;
            fallenTime = 0;
            wasHeld = false;
        }

        private void ResolveTableOverlap()
        {
            var support = controller.Tabletop;
            if (!support) return;
            foreach (var collider in GetComponents<Collider>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                if (Physics.ComputePenetration(collider, transform.position, transform.rotation,
                    support, support.transform.position, support.transform.rotation,
                    out _, out float distance) && distance > 0)
                {
                    float lift = support.bounds.max.y - collider.bounds.min.y + .002f;
                    transform.position += Vector3.up * Mathf.Max(0, lift);
                    Physics.SyncTransforms();
                }
            }
        }

        private void LateUpdate()
        {
            if (!controller || !controller.TableLocked)
            {
                if (controller) transform.SetLocalPositionAndRotation(home, homeRotation);
                item.SetSelected(false);
                return;
            }
            CheckTablePlacement();
            bool held = Held;
            item.SetSelected(!held && ((handGrab && handGrab.isActiveAndEnabled &&
                handGrab.State == InteractableState.Hover) || (rightGrab && rightGrab.isActiveAndEnabled &&
                rightGrab.State == InteractableState.Hover)));
            if (held && AssistedPour) ApplyAssistedPose();
            else if (held && ReturningToHand)
            {
                returnElapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(returnElapsed / ReturnDuration));
                transform.SetPositionAndRotation(Vector3.Lerp(returnStart.position, handTarget.position, t),
                    Quaternion.Slerp(returnStart.rotation, handTarget.rotation, t));
                if (t >= 1) ReturningToHand = false;
            }
            else if (!held) AssistedPour = ReturningToHand = false;
            if (held != wasHeld)
            {
                if (!held)
                {
                    // Hand tracking can place the cup partly inside the tabletop.
                    // Resolve that overlap before handing control back to gravity.
                    Physics.SyncTransforms();
                    ResolveTableOverlap();
                    body.isKinematic = false;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                wasHeld = held;
            }
            if (!held && controller.TableLocked)
            {
                var p = controller.table.InverseTransformPoint(transform.position);
                bool fallen = p.y < .55f || Mathf.Abs(p.x) > 1.5f || Mathf.Abs(p.z) > 1.1f;
                fallenTime = fallen ? fallenTime + Time.deltaTime : 0;
                if (fallenTime > 1.5f) Restore();
            }
        }
    }
}
