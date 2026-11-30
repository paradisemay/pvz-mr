"""Build the editable low-poly secret pistol and export its Unity FBX."""

import bpy
from pathlib import Path

project = Path(__file__).resolve().parents[1]
output = project / "Assets/_Project/Resources/Secret"
output.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)


def block(name, location, size, bevel=0.003):
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        modifier = obj.modifiers.new("One-facet edges", "BEVEL")
        modifier.width = bevel
        modifier.segments = 1
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    return obj


def polygon(name, vertices, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


# Blender -Y becomes Unity +Z: the barrel points away from the hand.
block("Slide", (0, -0.016, 0.050), (0.058, 0.183, 0.038), 0.005)
block("Frame", (0, 0.003, 0.018), (0.056, 0.141, 0.030), 0.004)
block("FrontSight", (0, -0.091, 0.074), (0.008, 0.010, 0.012), 0.001)
block("RearSight", (0, 0.066, 0.074), (0.029, 0.008, 0.012), 0.001)
block("GripPanelLeft", (-0.026, 0.057, -0.045), (0.006, 0.045, 0.074), 0.003)
block("GripPanelRight", (0.026, 0.057, -0.045), (0.006, 0.045, 0.074), 0.003)
block("MagazineBase", (0, 0.066, -0.101), (0.061, 0.053, 0.009), 0.002)

# Angled grip, extruded sideways, makes the silhouette recognisable without a stock cube.
side = [(0.027, 0.023, 0.006), (0.027, 0.078, 0.006),
        (0.027, 0.094, -0.096), (0.027, 0.036, -0.096)]
vertices = side + [(-x, y, z) for x, y, z in side]
polygon("AngledGrip", vertices, [(0, 1, 2, 3), (7, 6, 5, 4),
                                (0, 4, 5, 1), (1, 5, 6, 2),
                                (2, 6, 7, 3), (3, 7, 4, 0)])

# Open trigger guard: three slender pieces and a separate trigger.
block("GuardFront", (0, -0.050, -0.012), (0.008, 0.009, 0.039), 0.001)
block("GuardBottom", (0, -0.013, -0.030), (0.008, 0.082, 0.008), 0.001)
block("GuardRear", (0, 0.027, -0.016), (0.008, 0.008, 0.030), 0.001)
block("Trigger", (0, -0.003, -0.004), (0.007, 0.010, 0.028), 0.001)

bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.013, depth=0.008,
                                    location=(0, -0.112, 0.049), rotation=(1.5707963, 0, 0))
bpy.context.object.name = "MuzzleRing"

bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=str(output / "SecretPistol.fbx"), use_selection=True,
                         object_types={"MESH"}, add_leaf_bones=False,
                         axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                         path_mode="STRIP")
bpy.ops.wm.save_as_mainfile(filepath=str(project / "tools/SecretPistol.blend"))
