"""Render baked fluid animation as PNG frames, then encode using Blender FFmpeg."""
import bpy
from pathlib import Path

OUT = Path(__file__).resolve().parent / 'final'
bpy.ops.wm.open_mainfile(filepath=str(OUT / 'pouring.blend'))
scene = bpy.context.scene
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.frame_set(90)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 32
scene.render.resolution_x = 1920
scene.render.resolution_y = 1080
for index, name in enumerate(('Pour overview', 'Pour closeup'), 1):
    scene.camera = bpy.data.objects[name]
    scene.render.filepath = str(OUT / ('view%02d.png' % index))
    if not Path(scene.render.filepath).exists():
        bpy.ops.render.render(write_still=True)

scene.camera = bpy.data.objects['Pour overview']
scene.camera.data.lens = 55
scene.render.engine = 'CYCLES'
scene.cycles.samples = 12
scene.eevee.use_raytracing = True
scene.eevee.taa_render_samples = 32
scene.render.resolution_x = 1280
scene.render.resolution_y = 720
frames = OUT / 'frames_cycles_fullview'
frames.mkdir(exist_ok=True)
for frame in range(1, 145):
    image = frames / ('%04d.png' % frame)
    if image.exists():
        continue
    scene.frame_set(frame)
    scene.render.filepath = str(image)
    bpy.ops.render.render(write_still=True)

domain = bpy.data.objects['FLIP liquid domain']
domain.modifiers['Mantaflow FLIP solver'].domain_settings.cache_directory = '//cache'
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'pouring.blend'))
edit = bpy.data.scenes.new('Video assembly from rendered frames')
edit.render.resolution_x = 1280
edit.render.resolution_y = 720
edit.render.resolution_percentage = 100
edit.render.fps = 24
edit.frame_start = 1
edit.frame_end = 144
edit.sequence_editor_create()
strip = edit.sequence_editor.sequences.new_image('Rendered simulation frames', str(frames / '0001.png'), channel=1, frame_start=1)
for frame in range(2, 145):
    strip.elements.append('%04d.png' % frame)
edit.render.image_settings.file_format = 'FFMPEG'
edit.render.ffmpeg.format = 'MPEG4'
edit.render.ffmpeg.codec = 'H264'
edit.render.ffmpeg.constant_rate_factor = 'HIGH'
edit.render.filepath = str(OUT / 'simulation.mp4')
bpy.ops.render.render(animation=True, scene=edit.name)
print('DELIVERY_RENDER_COMPLETE', flush=True)
