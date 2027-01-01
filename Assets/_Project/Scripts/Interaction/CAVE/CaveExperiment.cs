#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System.Collections.Concurrent;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MRLab
{
    [DefaultExecutionOrder(50)]
    public sealed class CaveExperiment : MonoBehaviour
    {
        public ElephantToothpasteExperiment experiment;
        public TMP_Text display;
        public bool useRoom;
        enum Command { Next, Previous, Pour, Reset }
        readonly ConcurrentQueue<Command> queue = new ConcurrentQueue<Command>();
#if MRLAB_NSPACE
        NSpaceToolSingleton room;
#endif
        int index;
        bool pouring;
#if MRLAB_NSPACE
        bool latched;
#endif
        float confirmUntil = -1;
        int lastView = -1;

        void OnEnable()
        {
            if (!useRoom) return;
#if MRLAB_NSPACE
            room = NSpaceToolSingleton.Instance;
            room.OnButtonNotify_A += Next;
            room.OnButtonNotify_B += Previous;
            room.OnButtonNotify_TRIGGER += Pour;
            room.OnButtonNotify_MENU += ResetRequest;
#else
            Debug.LogError("Five-screen mode requires nSpace and MRLAB_NSPACE. Open 02_CAVE_Preview for keyboard input.");
            enabled = false;
#endif
        }

        void OnDisable()
        {
#if MRLAB_NSPACE
            if (room != null)
            {
                room.OnButtonNotify_A -= Next;
                room.OnButtonNotify_B -= Previous;
                room.OnButtonNotify_TRIGGER -= Pour;
                room.OnButtonNotify_MENU -= ResetRequest;
                room = null;
            }
#endif
            while (queue.TryDequeue(out _)) { }
        }

#if MRLAB_NSPACE
        void Next(NSpaceButtonState s) { if (s == NSpaceButtonState.Press) queue.Enqueue(Command.Next); }
        void Previous(NSpaceButtonState s) { if (s == NSpaceButtonState.Press) queue.Enqueue(Command.Previous); }
        void Pour(NSpaceButtonState s) { if (s == NSpaceButtonState.Press) queue.Enqueue(Command.Pour); }
        void ResetRequest(NSpaceButtonState s) { if (s == NSpaceButtonState.Press) queue.Enqueue(Command.Reset); }

#endif
        void Start() => Choose(0);

        void Choose(int start, int direction = 1)
        {
            experiment.CancelSelection();
            var cups = experiment.reagents;
            for (int i = 0; i < cups.Length; i++)
            {
                index = (start + direction * i + cups.Length) % cups.Length;
                if (experiment.Session.Has(cups[index].reagent)) continue;
                experiment.Select(cups[index]);
                return;
            }
        }

        void Update()
        {
            var session = experiment.Session;
            if (pouring && !session.IsAdding)
            {
                pouring = false;
                Choose(index + 1);
            }
#if MRLAB_NSPACE
            float x = room == null ? 0 : room.ContollerStickValue.x;
            if (Mathf.Abs(x) < .3f) latched = false;
            if (!latched && Mathf.Abs(x) >= .6f)
            {
                latched = true;
                queue.Enqueue(x > 0 ? Command.Next : Command.Previous);
            }
#endif
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.rightArrowKey.wasPressedThisFrame) queue.Enqueue(Command.Next);
                if (k.leftArrowKey.wasPressedThisFrame) queue.Enqueue(Command.Previous);
                if (k.enterKey.wasPressedThisFrame) queue.Enqueue(Command.Pour);
                if (k.rKey.wasPressedThisFrame) queue.Enqueue(Command.Reset);
                if (k.escapeKey.wasPressedThisFrame) Application.Quit();
            }
            while (queue.TryDequeue(out var cmd))
            {
                if (session.IsAdding) continue;
                if (cmd == Command.Reset)
                {
                    if (Time.unscaledTime > confirmUntil)
                    {
                        confirmUntil = Time.unscaledTime + 2;
                        continue;
                    }
                    experiment.ResetExperiment();
                    Choose(0);
                }
                else if (cmd == Command.Pour && experiment.Selected)
                {
                    experiment.AddSelected();
                    pouring = session.IsAdding;
                }
                else if (cmd == Command.Next) Choose(index + 1);
                else if (cmd == Command.Previous) Choose(index - 1, -1);
                confirmUntil = -1;
            }
            Refresh(session);
        }

        void Refresh(ExperimentSession s)
        {
            bool confirm = Time.unscaledTime <= confirmUntil;
            int percent = Mathf.RoundToInt(s.Progress * 100);
            int view = (((s.Step * 5 + index) * 3 + (int)s.Stage) * 101 + percent) * 4
                + (confirm ? 2 : 0) + (s.IsAdding ? 1 : 0);
            if (view == lastView) return;
            lastView = view;
            string state = s.Stage == ExperimentStage.Ready ? "准备中" :
                s.Stage == ExperimentStage.Reacting ? $"反应中  {percent}%" : "反应结束";
            string selection = experiment.Selected ? experiment.Selected.DisplayName : "全部已加入";
            string action = confirm ? "再按一次确认重置" : (s.IsAdding ? "正在倾倒  " : "当前  ") + selection;
            string keys = useRoom ? "摇杆左右或 B / A   切换试剂\n扳机   倾倒      MENU 两次   重置" :
                "左右方向键   切换试剂\n回车   倾倒      R 两次   重置";
            display.text = $"<size=40>大象牙膏实验</size>\n{state}     已加入 {s.Step} / 4\n\n<color=#78E5DA>{action}</color>\n\n<size=25>{keys}</size>";
        }
    }
}
#endif
