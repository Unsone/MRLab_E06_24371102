# FoamLab — a hands-on virtual chemistry lab

[中文](../README.md) · [Windows builds and demo videos](https://github.com/Unsone/MRLab_E06_24371102/releases/latest)

Pour a reagent, straighten your wrist to stop the stream, then watch a jet of foam bend, land and spread across the table. Try adding detergent late. Only gas produced after the detergent arrives can form stable foam.

![Recorded desktop reaction](Portfolio/reaction.gif)

## Implementation

- **Shared behavior.** [ExperimentSession](../Assets/_Project/Scripts/Core/ExperimentSession.cs) separates reagent consumption from visual output. The model tracks the remaining reactant and integrates newly produced gas on each step. The timing and quantities are illustrative.
- **Pouring.** [LiquidSurfaceMotion](../Assets/_Project/Scripts/Experiment/LiquidSurfaceMotion.cs) finds a level plane from volume samples in cup space, clips the mesh and caps the opening. The height above the lowest rim point controls flow. A small tube mesh connects the rim to the liquid inside the receiving flask.
- **Procedural geometry.** [ViscousFoam](../Assets/_Project/Scripts/Experiment/ViscousFoam.cs) emits volume-carrying points. After contact, the points settle and expand. [FoamSurfaceMesh](../Assets/_Project/Scripts/Experiment/FoamSurfaceMesh.cs) extracts a continuous surface using marching tetrahedra and shared edge intersections.
- **Spatial input.** Desktop mouse picking, Quest near-hand interaction and five-view CAVE controls feed the same experiment. [CaveExperiment](../Assets/_Project/Scripts/Interaction/CAVE/CaveExperiment.cs) queues controller events and consumes them on Unity’s main thread. The vendor SDK owns device tracking and projection.
- **Asset workflow.** I adapted Hunyuan3D 2.1 inference to AMD DirectML, repaired occluded vessel interiors in Blender, and kept collision and interaction anchors separate from visual meshes. The [offline lighting study](../RenderStudies/AdvancedLab/README.md) is separate from the real-time URP renderer.

## Run

Extract the Windows package and run `PC/ElephantToothpaste.exe`. Left-click a cup, click the flask to pour, then click a free spot on the table. Right-drag to orbit and scroll to zoom. R resets the experiment. In the single-screen CAVE preview, use Left/Right, Enter and a double press of R.

For development, open the project in Unity 2022.3.62f3c1 on Windows. Load `Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity`. The **MRLab → Release** menu runs checks and builds the saved scenes. The five-screen build additionally requires the separately supplied nSpace SDK 1.2.0. The preview does not certify tracking, alignment or frame rate on a physical installation.

[Build guide](README.md) · [Validation](Validation.md) · [Third-party assets](ThirdPartyAssets.md)
