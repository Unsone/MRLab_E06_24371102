using System;

namespace MRLab
{
    public enum Reagent { Peroxide, Soap, Color, Catalyst }
    public enum ExperimentStage { Ready, Reacting, Completed }

    // 这里仅计算试剂反应，场景显示由主控制器处理。
    public sealed class ExperimentSession
    {
        public static readonly string[] ReagentNames = { "过氧化氢溶液", "洗洁精", "食用色素", "酵母催化液" };
        // 开始产气前等待一秒。
        public const float InductionDuration = 1f;
        public const float ReactionDuration = 7f; // 演示总时长包含等待时间，数值仅用于教学。
        // 每种试剂用一个标记记录是否加过。
        private readonly bool[] present = new bool[4];
        // 记住正在倒入的试剂。
        private Reagent pending;
        // 记录本次倾倒是否已经计入实验。
        private bool committed;
        public ExperimentStage Stage { get; private set; }
        public bool IsAdding { get; private set; }
        // 统计已经倒入的杯数。
        public int Step { get; private set; }
        public float ReactionTime { get; private set; }
        // 用 1 表示一整份过氧化氢，0 表示用完。
        public float RemainingPeroxide { get; private set; }
        public float FoamAmount { get; private set; }
        // 只统计加入色素后新生成的有色泡沫。
        public float DyedFoamAmount { get; private set; }
        public float GasAmount { get; private set; }
        // 用累计产气量表示反应进度。
        public float Progress => GasAmount;
        public bool IsProducingGas => Stage == ExperimentStage.Reacting && ReactionTime > InductionDuration;
        public string Message { get; private set; }
        public event Action Changed;
        // 按试剂编号查询是否加过。
        public bool Has(Reagent reagent) => present[(int)reagent];

        // 新实验从空瓶开始。
        public ExperimentSession() { Reset(); }

        public bool TryAdd(Reagent reagent)
        {
            // 上一杯没倒完时禁止再次倾倒。
            if (IsAdding) { SetMessage("当前正在倾倒，请等待倾倒完成。"); return false; }
            // 每杯试剂只能使用一次。
            if (Has(reagent)) { SetMessage(ReagentNames[(int)reagent] + "这一份已用完；重置可重新实验。"); return false; }
            // 记下准备加入的试剂。
            pending = reagent;
            // 新的一杯还没有计入实验。
            committed = false;
            // 倾倒期间锁定其他烧杯。
            IsAdding = true;
            SetMessage("正在添加" + ReagentNames[(int)reagent] + "……");
            return true;
        }

        // 液体开始倒入时就判断是否触发反应。
        public void CommitAddition()
        {
            // 防止同一杯被重复计入。
            if (!IsAdding || committed) return;
            committed = true;
            // 标记这种试剂已经加入。
            present[(int)pending] = true;
            // 已加入的杯数加一。
            Step++;
            // 加入过氧化氢时将剩余量设为一整份。
            if (pending == Reagent.Peroxide) RemainingPeroxide = 1;
            // 酵母遇到尚未耗尽的过氧化氢时开始反应。
            if (Has(Reagent.Peroxide) && Has(Reagent.Catalyst) && RemainingPeroxide > 0)
                Stage = ExperimentStage.Reacting;
            DescribeContents();
        }

        public void FinishAddition()
        {
            if (!IsAdding) return;
            // 如果之前还没计入这杯试剂，就在这里补记。
            CommitAddition();
            // 允许倒入下一杯。
            IsAdding = false;
            DescribeContents();
        }

        public void Tick(float seconds)
        {
            // 只在反应中按有效的时间步长更新。
            if (Stage != ExperimentStage.Reacting || seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            // 反应计时最多到七秒。
            ReactionTime = Math.Min(ReactionDuration, ReactionTime + seconds);
            // 扣除开头一秒的等待时间。
            float activeTime = Math.Max(0, ReactionTime - InductionDuration);
            // 用指数衰减模拟过氧化氢先快后慢的消耗过程。
            float remaining = ReactionTime >= ReactionDuration ? 0 : (float)Math.Exp(-.8 * activeTime);
            // 用这一步消耗的过氧化氢比例估算产气量。
            float produced = Math.Max(0, RemainingPeroxide - remaining);
            // 保存剩余量供下一步计算。
            RemainingPeroxide = remaining;
            // 累加本次产生的气体。
            GasAmount += produced;
            // 有洗洁精时才把新产生的气体计入泡沫。
            if (Has(Reagent.Soap))
            {
                FoamAmount += produced;
                // 已加入色素时才累计有色泡沫。
                if (Has(Reagent.Color)) DyedFoamAmount += produced;
            }
            // 达到设定时间就结束反应。
            if (ReactionTime >= ReactionDuration) { Stage = ExperimentStage.Completed; DescribeContents(); }
            else DescribeContents();
        }

        private void DescribeContents()
        {
            // 根据泡沫总量选择结束提示。
            if (Stage == ExperimentStage.Completed)
                SetMessage(FoamAmount > .03f ? "反应结束：泡沫已落下堆积。剩余试剂仍可添加，但不会重新产气。" : "反应结束：氧气已逸散。现在补洗洁精，也不会重新喷出大量泡沫。");
            // 在第一秒显示等待提示。
            else if (Stage == ExperimentStage.Reacting && ReactionTime <= InductionDuration)
                SetMessage("反应物已接触，正在积累气体；约 1 秒后开始喷发。");
            // 说明当前为什么会出现泡沫或气泡。
            else if (Stage == ExperimentStage.Reacting)
                SetMessage(Has(Reagent.Soap) ? "正在产气：洗洁精稳定气泡，连续泡沫冲出瓶口后落下堆积。" : "正在分解产气：没有洗洁精，气泡容易破裂，难以形成稳定泡沫柱。");
            // 提示用户还缺哪种试剂。
            else if (!Has(Reagent.Peroxide)) SetMessage("可自由添加。容器内还没有过氧化氢，不会发生本实验的产气反应。");
            else SetMessage("过氧化氢已加入；加入酵母催化液后会明显产气。洗洁精用于稳定泡沫，色素只染色。");
        }

        // 更新提示时通知所有监听对象。
        public void SetMessage(string message) { Message = message; Changed?.Invoke(); }
        public void Reset()
        {
            // 将所有试剂标为未使用。
            Array.Clear(present, 0, present.Length);
            // 回到准备阶段。
            Stage = ExperimentStage.Ready;
            // 清除本次倾倒状态。
            IsAdding = committed = false;
            // 将已加杯数归零。
            Step = 0;
            // 清空反应计时和各项用量。
            ReactionTime = RemainingPeroxide = FoamAmount = DyedFoamAmount = GasAmount = 0;
            SetMessage("任意顺序添加试剂。色素可选；先选试剂，再点击烧瓶。");
        }
    }
}
