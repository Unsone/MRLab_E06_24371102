using System.Collections;
using UnityEngine;

namespace MRLab
{
    public sealed class ElephantToothpasteExperiment : MonoBehaviour
    {
        // 保存场景中各个烧杯的引用。
        public LabItem[] reagents;
        // 将锥形瓶口设为倾倒目标。
        public Transform pourTarget;
        // 用这个物体显示瓶内液体。
        public Transform liquid;
        public Renderer liquidRenderer;
        public Transform foam;
        public ParticleSystem bubbles;
        // 没有液柱模型时用线条画出水流。
        public LineRenderer stream;
        public FlipPourRuntime flipPour;
        public LightweightPour lightweightPour;
        public ExperimentSession Session { get; private set; }
        public LabItem Selected { get; private set; }
        public string HoverName { get; set; }
        public ViscousFoam FoamEffect { get; private set; }
        // 保存烧杯的初始位置和角度，方便重置。
        private Vector3[] initialPositions;
        private Quaternion[] initialRotations;
        private MaterialPropertyBlock liquidProperties;
        // 记住拿起前的位置，方便取消时放回。
        private Vector3 pickupPosition;
        private Quaternion pickupRotation;
        private Vector3[] liquidScales, liquidPositions;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Session = new ExperimentSession();
            FoamEffect = foam.GetComponent<ViscousFoam>();
            // 为各烧杯的初始位置和角度分配空间。
            initialPositions = new Vector3[reagents.Length];
            initialRotations = new Quaternion[reagents.Length];
            // 为各杯的液体数据分配空间。
            liquidScales = new Vector3[reagents.Length];
            liquidPositions = new Vector3[reagents.Length];
            for (int i = 0; i < reagents.Length; i++)
            {
                initialPositions[i] = reagents[i].transform.localPosition;
                initialRotations[i] = reagents[i].transform.localRotation;
                // 找到这个烧杯里的液体物体。
                var contents = reagents[i].transform.Find("ReagentLiquid");
                if (contents)
                {
                    // 保存液体的初始大小。
                    liquidScales[i] = contents.localScale;
                    // 保存液体在杯内的初始位置。
                    liquidPositions[i] = contents.localPosition;
                    // 如果液体还没有液面控制脚本，就给它加上。
                    if (!contents.GetComponent<LiquidSurfaceMotion>())
                        contents.gameObject.AddComponent<LiquidSurfaceMotion>();
                }
            }
            // 准备单独设置瓶内液体的颜色。
            liquidProperties = new MaterialPropertyBlock();
            // 将场景恢复到初始状态。
            ResetExperiment();
        }

        private void FixedUpdate()
        {
            // 按固定的物理步长推进反应。
            Session.Tick(Time.fixedDeltaTime);
            // 将反应产生的泡沫数据交给泡沫脚本。
            FoamEffect.SetProduction(Session.FoamAmount, Session.Has(Reagent.Color),
                Session.IsProducingGas && Session.Has(Reagent.Soap));
            // 产气时如果没有洗洁精，就显示气泡。
            bool gasVisible = Session.IsProducingGas && !Session.Has(Reagent.Soap);
            if (gasVisible)
            {
                var emission = bubbles.emission;
                // 剩余过氧化氢越少，每秒产生的气泡越少。
                emission.rateOverTime = 10 + 80 * Session.RemainingPeroxide;
                if (!bubbles.isPlaying) bubbles.Play();
            }
            // 停止产生新气泡，让已有气泡自然消失。
            else if (bubbles.isPlaying) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void Select(LabItem item)
        {
            if (!item) return;
            // 点击锥形瓶时尝试倒入选中的试剂。
            if (item.isVessel) { AddSelected(); return; }
            // 倾倒期间禁止切换烧杯。
            if (Session.IsAdding) { Session.SetMessage("正在倾倒，请稍候。"); return; }
            // 手里一次只能拿一只烧杯。
            if (Selected && Selected != item) { Session.SetMessage("请先放下手中的烧杯，再拿另一只。"); return; }
            // 忽略对同一只烧杯的重复点击。
            if (Selected == item) return;
            // 记下拿起前的位置和角度。
            pickupPosition = item.transform.position; pickupRotation = item.transform.rotation;
            // 记录当前拿的是哪只烧杯。
            Selected = item;
            // 显示杯底的蓝色光环。
            Selected.SetSelected(true);
            Session.SetMessage("已选中" + item.DisplayName + "，点击中央反应容器添加。");
        }

        public void CancelSelection()
        {
            // 倾倒期间不能取消选择。
            if (Session.IsAdding) return;
            // 把烧杯放回拿起前的位置。
            if (Selected) { Selected.transform.SetPositionAndRotation(pickupPosition, pickupRotation); Selected.SetSelected(false); }
            // 清空当前选择。
            Selected = null;
            Session.SetMessage("已取消选择。点击烧杯重新拿起。");
        }

        public bool PlaceSelected(Vector3 position)
        {
            // 只有手中有杯且未在倾倒时才能放下。
            if (!Selected || Session.IsAdding) return false;
            // 按原来的角度把杯子放到指定位置。
            Selected.transform.SetPositionAndRotation(position, pickupRotation);
            // 放下后取消选中。
            Selected.SetSelected(false); Selected = null;
            Session.SetMessage("烧杯已放下，可以拿起其他试剂。");
            return true;
        }

        public void AddSelected()
        {
            // 没选烧杯时提示用户先选一杯。
            if (!Selected) { Session.SetMessage("请先点击一个试剂烧杯，或按数字键 1—4 选择。"); return; }
            var contents = Selected.transform.Find("ReagentLiquid");
            // 等杯内液面准备好再倾倒。
            if (!contents || !contents.TryGetComponent<LiquidSurfaceMotion>(out var surface) || !surface.Ready)
            {
                Session.SetMessage("液面尚未初始化，请稍后再试。");
                return;
            }
            // 通过试剂检查后启动倾倒动画。
            if (Session.TryAdd(Selected.reagent)) StartCoroutine(Pour(Selected));
        }

        // 手动倾倒时直接处理实验结果，跳过自动动画。
        public bool AddByDirectPour(LabItem item)
        {
            // 检查手中的烧杯是否允许使用。
            if (!item || item.isVessel || !Session.TryAdd(item.reagent)) return false;
            // 把手动倒入的试剂计入实验。
            Session.CommitAddition();
            var contents = item.transform.Find("ReagentLiquid");
            // 隐藏空杯里的液体。
            if (contents) contents.gameObject.SetActive(false);
            // 允许下一次倾倒。
            Session.FinishAddition();
            // 更新锥形瓶里的液体。
            UpdateLiquid();
            return true;
        }

        public void PreviewDirectPour(float fraction)
        {
            liquid.gameObject.SetActive(true);
            // 将当前这一杯已倒出的部分算入液面高度。
            float height = .022f + (Session.Step + Mathf.Clamp(fraction, 0, reagents.Length)) * .008f;
            // 液面升高时让液体底部保持原位。
            liquid.localPosition = new Vector3(0, height, 0);
            liquid.localScale = new Vector3(.14f, height, .14f);
        }

        private IEnumerator Pour(LabItem item)
        {
            // 倾倒时隐藏选中光环。
            item.SetSelected(false);
            // 记住倒完后烧杯要回到的位置和角度。
            var sourcePosition = item.transform.position;
            var sourceRotation = item.transform.rotation;
            var contents = item.transform.Find("ReagentLiquid");
            // 获取控制杯内液面的脚本。
            var surface = contents.GetComponent<LiquidSurfaceMotion>();
            // 在瓶口上方 10.5 厘米处设置倾倒支点。
            var pivot = pourTarget.position + Vector3.up * .105f;
            // 算出杯嘴相对杯子中心的偏移，去掉原有旋转的影响。
            var offset = Quaternion.Inverse(sourceRotation) * (item.pourSpout.position - sourcePosition);
            // 算出直立时能让杯嘴对准支点的烧杯位置。
            var upright = pivot - offset;
            // 先向上抬起烧杯，避开其他杯子。
            var lifted = new Vector3(sourcePosition.x, upright.y, sourcePosition.z);
            yield return MoveItem(item.transform, sourcePosition, lifted, sourceRotation, Quaternion.identity, .22f);
            // 将烧杯平移到瓶口上方。
            yield return MoveItem(item.transform, lifted, upright, Quaternion.identity, Quaternion.identity, .30f);
            // 仅在指定了流体求解器时使用 FLIP。
            if (flipPour)
            {
                // 将烧杯倾斜 65 度。
                var rotation = Quaternion.Euler(0, 0, -65);
                // 转动烧杯时让杯嘴保持在支点处。
                var destination = pivot - rotation * offset;
                yield return MoveItem(item.transform, upright, destination, Quaternion.identity, rotation, .3f);
                // 运行粒子仿真时隐藏原来的液体模型。
                contents.gameObject.SetActive(false);
                liquid.gameObject.SetActive(false);
                // 开始模拟液体粒子的运动。
                flipPour.Begin(item, pourTarget.parent);
                // 将这杯试剂计入实验。
                Session.CommitAddition();
                yield return new WaitForSeconds(3f);
            }
            else
            {
                // 根据实际液面高度逐步倒空烧杯。
                yield return DrainCup(item, surface, pivot);
                // 隐藏空杯内的液体。
                contents.gameObject.SetActive(false);
                UpdateLiquid();
            }
            // 将烧杯转回直立状态。
            yield return MoveItem(item.transform, item.transform.position, upright,
                item.transform.rotation, Quaternion.identity, .32f);
            // 移回拿起位置的上方。
            yield return MoveItem(item.transform, upright, lifted, Quaternion.identity, Quaternion.identity, .3f);
            // 将烧杯降回原来的位置和角度。
            yield return MoveItem(item.transform, lifted, sourcePosition, Quaternion.identity, sourceRotation, .22f);
            // 结束倾倒，空杯仍留在手中。
            Session.FinishAddition();
            Session.SetMessage("已倒入试剂，空烧杯仍在手中；点击空闲台面放下。");
            UpdateLiquid();
        }

        private IEnumerator DrainCup(LabItem item, LiquidSurfaceMotion surface, Vector3 pivot)
        {
            // 读取倾倒前的瓶内液面高度。
            float previousHeight = Session.Step == 0 ? 0 : liquid.localScale.y;
            // 计算多加一杯后的目标高度。
            float targetHeight = .022f + (Session.Step + 1) * .008f;
            // 开始时杯内还剩一整份试剂。
            float remaining = 1;
            bool started = false;
            float elapsed = 0;
            var receiver = liquid.GetComponent<MeshFilter>();
            // 找到瓶内液体模型顶部的局部高度。
            float top = receiver ? receiver.sharedMesh.bounds.max.y : 1;
            while (remaining > .0001f)
            {
                // 限制每次计算的时间，避免画面卡顿时液量突变。
                float dt = Mathf.Min(Time.deltaTime, .05f);
                elapsed += dt;
                // 先倾斜到 55 度，再慢慢转到 99 度。
                float tilt = elapsed < .48f ? Mathf.SmoothStep(0, 55, elapsed / .48f)
                    : Mathf.Lerp(55, 99, (elapsed - .48f) / 1.65f);
                item.transform.rotation = Quaternion.AngleAxis(-tilt, Vector3.forward);
                // 让杯沿最低点始终对准倾倒支点。
                if (tilt > .01f) item.transform.position += pivot - surface.OutletPosition;

                // 液面超过杯沿最低点才会出液。
                float rate = surface.OutflowRate();
                // 没有液体流出时隐藏液柱。
                if (rate <= 0)
                {
                    stream.enabled = false;
                    if (lightweightPour) lightweightPour.Clear();
                    yield return null;
                    continue;
                }
                // 只在首次出液时执行这段初始化。
                if (!started)
                {
                    started = true;
                    // 从杯嘴开始生成液柱。
                    if (lightweightPour) lightweightPour.Begin(item.pourSpout, pourTarget);
                    // 开始出液时将试剂计入实验。
                    Session.CommitAddition();
                    UpdateLiquid();
                }
                // 扣除这一帧流出的液量，最低为零。
                remaining = Mathf.Max(0, remaining - rate * dt / 1.25f);
                // 降低烧杯内的液面。
                surface.SetFillFraction(remaining);
                // 烧杯里的液体越少，瓶内液面越高。
                float height = Mathf.Lerp(targetHeight, previousHeight, remaining);
                liquid.localScale = new Vector3(.14f, height, .14f);
                liquid.localPosition = new Vector3(0, height, 0);
                // 将液柱末端伸到瓶内液面下方。
                var end = liquid.TransformPoint(Vector3.up * top) - Vector3.up * .003f;
                // 让液柱起点略高于杯沿出液处。
                var start = surface.OutletPosition + Vector3.up * .001f;
                // 快倒完时让液柱逐渐变细。
                if (lightweightPour)
                    lightweightPour.SetLiquidEndpoints(start, end, rate * Mathf.Clamp01(remaining * 12));
                else
                {
                    // 没有液柱组件时改用线条画出水流。
                    stream.enabled = true;
                    DrawGravityStream(start, end, 1 - remaining);
                }
                yield return null;
            }
            // 倒空后清除液柱。
            if (lightweightPour) lightweightPour.Clear();
            stream.enabled = false;
            stream.positionCount = 2;
        }

        // 按重力下落轨迹绘制备用液柱。
        private void DrawGravityStream(Vector3 start, Vector3 end, float progress)
        {
            const int samples = 24;
            // 估算液体下落所需的时间。
            float travelTime = Mathf.Sqrt(2 * Mathf.Max(.02f, start.y - end.y) / 9.81f);
            // 反推出液体到达目标点所需的初速度。
            Vector3 velocity = (end - start - .5f * Physics.gravity * travelTime * travelTime) / travelTime;
            stream.positionCount = samples;
            // 快倒完时缩小线条宽度。
            stream.startWidth = .009f * Mathf.Sqrt(Mathf.Clamp01((1 - progress) * 4));
            stream.endWidth = stream.startWidth * .65f;
            // 沿下落轨迹逐点画出液柱。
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
                // 让动作在开始和结束时慢一些。
                float t = Mathf.SmoothStep(0, 1, elapsed / duration);
                // 平滑过渡到目标位置和角度。
                item.SetPositionAndRotation(Vector3.Lerp(from, to, t), Quaternion.Slerp(a, b, t));
                yield return null;
            }
            // 最后直接对齐目标，消除误差。
            item.SetPositionAndRotation(to, b);
        }

        private void UpdateLiquid()
        {
            // 锥形瓶为空时隐藏液体。
            liquid.gameObject.SetActive(Session.Step > 0);
            // 按已加入的杯数计算液面高度。
            float height = .022f + Session.Step * .008f;
            liquid.localPosition = new Vector3(0, height, 0);
            liquid.localScale = new Vector3(.14f, height, .14f);
            // 有色素时将瓶内液体设为蓝绿色。
            liquidProperties.SetColor("_BaseColor", Session.Has(Reagent.Color) ? new Color(.12f, .65f, .6f) : new Color(.8f, .88f, .87f));
            liquidRenderer.SetPropertyBlock(liquidProperties);
        }

        public void ResetExperiment()
        {
            // 停止还在进行的倾倒动画。
            StopAllCoroutines();
            // 清除流体粒子。
            if (flipPour) flipPour.Clear();
            // 清除轻量化液柱。
            if (lightweightPour) lightweightPour.Clear();
            // 清空选中的烧杯。
            Selected = null;
            // 清空指针下的物体名称。
            HoverName = "";
            for (int i = 0; i < reagents.Length; i++)
            {
                // 将各烧杯放回初始位置和角度。
                reagents[i].transform.localPosition = initialPositions[i];
                reagents[i].transform.localRotation = initialRotations[i];
                // 隐藏杯底光环。
                reagents[i].SetSelected(false);
                var contents = reagents[i].transform.Find("ReagentLiquid");
                if (contents)
                {
                    // 重新显示杯内液体。
                    contents.gameObject.SetActive(true);
                    // 恢复液体的初始大小。
                    contents.localScale = liquidScales[i];
                    // 恢复液体在杯中的初始位置。
                    contents.localPosition = liquidPositions[i];
                    // 将试剂补回初始量。
                    if (contents.TryGetComponent<LiquidSurfaceMotion>(out var surface)) surface.SetFillFraction(1);
                }
            }
            // 清除全部气泡。
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // 按原始大小显示泡沫物体。
            foam.gameObject.SetActive(true);
            foam.localScale = Vector3.one;
            // 清除上次实验的泡沫。
            FoamEffect.ResetFoam();
            // 重置备用液柱。
            stream.enabled = false;
            stream.positionCount = 2;
            stream.startWidth = .008f;
            stream.endWidth = .006f;
            // 清空反应数据。
            Session.Reset();
            // 更新锥形瓶的空瓶外观。
            UpdateLiquid();
        }
    }
}
