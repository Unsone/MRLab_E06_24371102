using Oculus.Interaction;
using UnityEngine;

namespace MRLab
{
    public sealed class VRPokeAction : MonoBehaviour
    {
        public enum Action { Reset = 1, Quit = 3 }
        public PokeInteractable poke;
        public VRExperimentController controller;
        public Action action;
        public Transform visual;
        private float lastPress = -1;
        private Vector3 rest;
        private Renderer face;
        private MaterialPropertyBlock colors;

        private void Awake()
        {
            rest = visual.localPosition;
            face = visual.GetComponent<Renderer>();
            colors = new MaterialPropertyBlock();
        }
        private void OnEnable() { poke.WhenPointerEventRaised += OnPointer; }
        private void OnDisable() { poke.WhenPointerEventRaised -= OnPointer; }
        private void OnPointer(PointerEvent evt)
        {
            if (evt.Type == PointerEventType.Hover) ColorFace(new Color(.15f, .85f, .8f));
            if (evt.Type == PointerEventType.Unhover) ColorFace(new Color(.04f, .65f, .6f));
            if (evt.Type == PointerEventType.Unselect || evt.Type == PointerEventType.Cancel)
            {
                visual.localPosition = rest;
                ColorFace(new Color(.04f, .65f, .6f));
            }
            if (evt.Type != PointerEventType.Select || Time.unscaledTime - lastPress < .4f) return;
            lastPress = Time.unscaledTime;
            visual.localPosition = rest + Vector3.forward * .008f;
            ColorFace(new Color(1, .75f, .2f));
            switch (action)
            {
                case Action.Reset: controller.ResetLab(); break;
                case Action.Quit: controller.QuitApplication(); break;
            }
        }

        private void ColorFace(Color color)
        {
            colors.SetColor("_BaseColor", color);
            face.SetPropertyBlock(colors);
        }
    }
}
