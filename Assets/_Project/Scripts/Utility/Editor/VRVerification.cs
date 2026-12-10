using System;
using System.IO;
using UnityEngine;

namespace MRLab.Editor
{
    public static class VRVerification
    {
        public static void Run()
        {
            var target = Vector3.zero;
            var spout = new Vector3(.02f, .12f, 0);
            var tilted = Quaternion.Euler(0, 0, 70) * Vector3.up;
            Require(VRExperimentController.IsPourAligned(spout, target, tilted, 55, .065f, .25f), "Aligned pour rejected");
            Require(!VRExperimentController.IsPourAligned(spout, target, Vector3.up, 55, .065f, .25f), "Upright cup accepted");
            Require(!VRExperimentController.IsPourAligned(new Vector3(.2f, .1f, 0), target, tilted, 55, .065f, .25f), "Missed mouth accepted");
            Require(!VRExperimentController.IsPourAligned(new Vector3(0, -.02f, 0), target, tilted, 55, .065f, .25f), "Pour from below accepted");
            Require(!VRExperimentController.IsPourAligned(new Vector3(0, .5f, 0), target, tilted, 55, .065f, .25f), "Distant pour accepted");
            var session = new ExperimentSession();
            Add(session, Reagent.Peroxide);
            Add(session, Reagent.Soap);
            Add(session, Reagent.Catalyst);
            Require(!session.TryAdd(Reagent.Peroxide), "Empty cup can add twice");
            for (int i = 0; i < 400; i++) session.Tick(.02f);
            Require(session.Stage == ExperimentStage.Completed && session.FoamAmount > .9f, "Reaction did not complete");
            session.Reset();
            Require(session.Step == 0 && session.FoamAmount == 0 && !session.Has(Reagent.Peroxide), "Reset retained chemistry");
            Add(session, Reagent.Peroxide);
            Add(session, Reagent.Catalyst);
            for (int i = 0; i < 400; i++) session.Tick(.02f);
            Require(session.GasAmount > .9f && session.FoamAmount == 0, "No-soap control failed");
            File.WriteAllText("Logs/VRLogicVerification.txt", "PASS: aligned/tilt/miss/below/range gates; empty-cup rejection; reaction completion; reset; no-soap control.\nThese are logic checks, not headset interaction or performance measurements.");
        }

        private static void Add(ExperimentSession session, Reagent reagent)
        {
            Require(session.TryAdd(reagent), "First addition rejected");
            session.CommitAddition();
            session.FinishAddition();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("VR verification: " + message);
        }
    }
}
