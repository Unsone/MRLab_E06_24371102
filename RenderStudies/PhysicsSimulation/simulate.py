"""Blender 4.2 Mantaflow FLIP pouring study; run with -- --preview for pilot bake."""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument('--preview', action='store_true')
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
run = OUT / ('pilot_thick_collision' if args.preview else 'final')
run.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(ROOT / 'RenderStudies/AdvancedLab/scene/view02_hybrid.blend'))
scene = bpy.context.scene
scene.frame_start = 1
scene.frame_end = 144
scene.render.fps = 24
scene.gravity = (0, 0, -9.81)

# Animated geometry needs fresh illumination rather than the static study's cache.
for material in bpy.data.materials:
    if material.use_nodes:
        principled = next((n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        output = next((n for n in material.node_tree.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        if principled and output:
            material.node_tree.links.new(principled.outputs['BSDF'], output.inputs['Surface'])
sun_data = bpy.data.lights.new('Dynamic sunlight', 'SUN')
sun_data.energy = 1.5
sun_data.angle = math.radians(5)
sun = bpy.data.objects.new('Dynamic sunlight', sun_data)
scene.collection.objects.link(sun)
sun.rotation_euler = (0.5, -0.6, -0.4)

for name in ('Cyan fluid in flask', 'Solution 0'):
    bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
cup = bpy.data.objects['Hunyuan / repaired beaker 0']
flask = bpy.data.objects['Hunyuan / repaired empty flask']

def activate(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

for obj in (cup, flask):
    obj.data = obj.data.copy()
    activate(obj)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

def collision_shell(name, profile, parent):
    vertices = []
    segments = 64
    for radius, height in profile:
        for i in range(segments):
            angle = 2 * math.pi * i / segments
            vertices.append((radius * math.cos(angle), radius * math.sin(angle), height))
    faces = []
    for j in range(len(profile)):
        for i in range(segments):
            a = j * segments + i
            b = j * segments + (i + 1) % segments
            c = ((j + 1) % len(profile)) * segments + (i + 1) % segments
            d = ((j + 1) % len(profile)) * segments + i
            faces.append((a, b, c, d))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    obj.parent = parent
    obj.hide_render = True
    obj.display_type = 'WIRE'
    mod = obj.modifiers.new('Liquid collision', 'FLUID')
    mod.fluid_type = 'EFFECTOR'
    mod.effector_settings.surface_distance = 0.5
    mod.effector_settings.subframes = 4

collision_shell('Beaker collision shell', [(0,0),(0.13,0),(0.13,0.28),(0.10,0.28),(0.10,0.035),(0,0.035)], cup)
collision_shell('Flask collision shell', [(0,0),(0.18,0),(0.18,0.05),(0.075,0.37),(0.075,0.51),(0.045,0.51),(0.045,0.37),(0.145,0.06),(0.145,0.035),(0,0.035)], flask)

cup.location = (-0.18, 0.08, 1.74)
for frame, angle in ((1, 0), (18, 0), (78, 80), (110, 85), (144, 0)):
    cup.rotation_euler = (0, math.radians(angle), 0)
    cup.keyframe_insert(data_path='rotation_euler', frame=frame)
scene.frame_set(1)

bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=0.075, depth=0.07, location=(-0.18, 0.08, 1.82))
source = bpy.context.object
source.name = 'Initial liquid volume inside beaker'
flow = source.modifiers.new('Initial liquid geometry', 'FLUID')
flow.fluid_type = 'FLOW'
flow.flow_settings.flow_type = 'LIQUID'
flow.flow_settings.flow_behavior = 'GEOMETRY'
source.hide_render = True
source.display_type = 'WIRE'

bpy.ops.mesh.primitive_cube_add(size=1, location=(0.06, 0.08, 1.62))
domain = bpy.context.object
domain.name = 'FLIP liquid domain'
domain.dimensions = (0.90, 0.65, 1.16)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
mod = domain.modifiers.new('Mantaflow FLIP solver', 'FLUID')
mod.fluid_type = 'DOMAIN'
settings = mod.domain_settings
settings.domain_type = 'LIQUID'
settings.resolution_max = 48 if args.preview else 96
settings.simulation_method = 'FLIP'
settings.flip_ratio = 0.95
settings.timesteps_min = 2
settings.timesteps_max = 8
settings.cache_frame_start = 1
settings.cache_frame_end = 144
settings.cache_type = 'ALL'
settings.cache_directory = str(run / 'cache')
settings.use_mesh = True
settings.mesh_scale = 2
settings.cache_data_format = 'UNI'
material = bpy.data.materials.new('Simulated cyan reagent')
material.use_nodes = True
p = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
p.inputs['Base Color'].default_value = (0.025, 0.35, 0.46, 1)
p.inputs['Transmission Weight'].default_value = 0.65
p.inputs['Roughness'].default_value = 0.12
p.inputs['IOR'].default_value = 1.333
domain.data.materials.append(material)

for name, pos, target, lens in (
    ('Pour overview', (1.8, -2.8, 2.45), (0.05, 0.08, 1.5), 65),
    ('Pour closeup', (-1.3, -1.7, 2.25), (0.1, 0.08, 1.55), 65),
):
    data = bpy.data.cameras.new(name)
    camera = bpy.data.objects.new(name, data)
    scene.collection.objects.link(camera)
    camera.location = pos
    camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    data.lens = lens
scene.camera = bpy.data.objects['Pour overview']
scene.render.resolution_x = 960 if args.preview else 1920
scene.render.resolution_y = 540 if args.preview else 1080
scene.render.resolution_percentage = 100
scene.cycles.samples = 16 if args.preview else 32
scene.render.threads_mode = 'FIXED'
scene.render.threads = 6
scene.render.image_settings.file_format = 'PNG'
activate(domain)
bpy.ops.wm.save_as_mainfile(filepath=str(run / 'pouring.blend'))
print('BAKE_STARTED', flush=True)
bpy.ops.fluid.bake_all()
print('BAKE_FINISHED', flush=True)
bpy.ops.wm.save_as_mainfile(filepath=str(run / 'pouring.blend'))
records = []
for frame in (1, 36, 62, 90, 130):
    scene.frame_set(frame)
    evaluated = domain.evaluated_get(bpy.context.evaluated_depsgraph_get())
    records.append({'frame': frame, 'liquid_vertices': len(evaluated.data.vertices)})
    scene.render.filepath = str(run / ('check_%03d.png' % frame))
    bpy.ops.render.render(write_still=True)
(run / 'bake_check.json').write_text(json.dumps(records, indent=2))
