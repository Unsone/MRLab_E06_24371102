"""Export the actual offline laboratory as editable Unity FBX geometry.

Fluid and vessels remain separate: an offline cache must never be labelled a
runtime FLIP simulation. Run using Blender's background Python entry point.
"""
from pathlib import Path
import bpy

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.open_mainfile(filepath=str(root / 'RenderStudies/PhysicsSimulation/final/pouring.blend'))
scene = bpy.context.scene
scene.frame_set(1)
output = root / 'Assets/_Project/Models/AdvancedLab'
output.mkdir(parents=True, exist_ok=True)
manifest = []
bpy.ops.object.select_all(action='DESELECT')
for obj in scene.objects:
    excluded = any(term in obj.name.lower() for term in ('fluid', 'liquid', 'collision', 'hunyuan', 'solution', 'foam', 'pour'))
    if obj.type == 'MESH' and not excluded and not obj.hide_render:
        obj.hide_set(False)
        obj.select_set(True)
        manifest.append(obj.name)
bpy.ops.export_scene.fbx(filepath=str(output / 'AdvancedLab.fbx'), use_selection=True,
    object_types={'MESH'}, bake_anim=False, axis_forward='-Z', axis_up='Y',
    use_mesh_modifiers=True, add_leaf_bones=False)
(output / 'ExportedObjects.txt').write_text('\n'.join(manifest), encoding='utf-8')
print('UNITY_ENVIRONMENT_EXPORTED', len(manifest), flush=True)
