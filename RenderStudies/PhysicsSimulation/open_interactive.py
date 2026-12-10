"""Configure a lightweight interactive inspection view without overwriting the scene."""
import bpy
from mathutils import Vector

scene = bpy.context.scene
names = {'Hunyuan / repaired beaker 0', 'Hunyuan / repaired empty flask', 'FLIP liquid domain'}
for obj in scene.objects:
    obj.hide_set(obj.name not in names)
    obj.select_set(False)
    if obj.name in names and obj.name != 'FLIP liquid domain':
        obj.display_type = 'WIRE'
domain = bpy.data.objects['FLIP liquid domain']
domain.modifiers['Mantaflow FLIP solver'].domain_settings.cache_directory = '//cache'
domain.color = (0.02, 0.55, 0.8, 1)
scene.frame_set(90)
scene.sync_mode = 'FRAME_DROP'
camera = bpy.data.objects['Pour overview']
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            space = area.spaces.active
            space.shading.type = 'SOLID'
            space.shading.color_type = 'OBJECT'
            space.overlay.show_floor = False
            space.overlay.show_axis_x = False
            space.overlay.show_axis_y = False
            space.region_3d.view_perspective = 'PERSP'
            space.region_3d.view_rotation = camera.rotation_euler.to_quaternion()
            space.region_3d.view_location = Vector((0.04, 0.08, 1.55))
            space.region_3d.view_distance = 1.65
print('Interactive inspection ready: Space playback, timeline scrub, middle mouse orbit.')
