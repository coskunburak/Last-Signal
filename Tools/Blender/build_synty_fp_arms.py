#!/usr/bin/env python3
"""Extracts first-person Synty arms and hands from Characters.fbx into VM_SyntyArms_Starter.fbx.

Strictly reads Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx without modifying
anything inside Assets/ThirdParty/. Keeps only arm, hand, and finger bones + faces belonging to
Character_Male_Face_01, centers the shoulder midpoint at (0, 0, 0), and exports a clean
Animation Rigging ready FBX viewmodel to Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx.
"""

from __future__ import annotations

import os
import sys
import bpy
import bmesh
from mathutils import Vector, Matrix


REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOURCE_FBX = os.path.join(
    REPO_ROOT, "Assets", "ThirdParty", "Synty", "PolygonStarter", "Models", "Characters.fbx"
)
OUTPUT_FBX = os.path.join(
    REPO_ROOT, "Assets", "LastSignal", "Art", "ViewModels", "VM_SyntyArms_Starter.fbx"
)

PREFERRED_MESH_NAME = "Character_Male_Face_01"
ARM_BONE_PREFIXES = (
    "Clavicle_",
    "Shoulder_",
    "Elbow_",
    "Hand_",
    "Thumb_",
    "IndexFinger_",
    "Finger_",
)


def is_kept_arm_bone(name: str) -> bool:
    return any(name.startswith(prefix) for prefix in ARM_BONE_PREFIXES)


def find_armature_and_mesh():
    arm_obj = None
    target_mesh = None
    extra_objects = []

    for obj in list(bpy.data.objects):
        if obj.type == "ARMATURE":
            arm_obj = obj
        elif obj.type == "MESH":
            if obj.name == PREFERRED_MESH_NAME and target_mesh is None:
                target_mesh = obj
            else:
                extra_objects.append(obj)
        else:
            extra_objects.append(obj)

    if arm_obj is None:
        raise RuntimeError("No Armature found in Characters.fbx")

    if target_mesh is None:
        for obj in extra_objects:
            if obj.type == "MESH":
                target_mesh = obj
                extra_objects.remove(obj)
                break

    if target_mesh is None:
        raise RuntimeError(f"Target mesh {PREFERRED_MESH_NAME} not found in Characters.fbx")

    for obj in extra_objects:
        bpy.data.objects.remove(obj, do_unlink=True)

    return arm_obj, target_mesh


def filter_arm_mesh_faces(mesh_obj, kept_bone_names: set[str]) -> tuple[int, int]:
    """Keeps only faces whose vertices are predominantly skinned to arm/hand/finger bones."""
    mesh = mesh_obj.data
    kept_group_indices = {
        vg.index for vg in mesh_obj.vertex_groups if vg.name in kept_bone_names
    }
    if not kept_group_indices:
        raise RuntimeError("No kept arm vertex groups found on target mesh")

    kept_vertex_indices = set()
    for v in mesh.vertices:
        arm_weight = 0.0
        other_weight = 0.0
        for g in v.groups:
            if g.group in kept_group_indices:
                arm_weight += g.weight
            else:
                other_weight += g.weight
        # Exclude vertices that are primarily weighted to Spine_03 / chest torso.
        if arm_weight >= 0.45 and arm_weight >= other_weight:
            kept_vertex_indices.add(v.index)

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    faces_to_delete = [
        f for f in bm.faces if any(v.index not in kept_vertex_indices for v in f.verts)
    ]
    bmesh.ops.delete(bm, geom=faces_to_delete, context="FACES")

    bm.verts.ensure_lookup_table()
    loose_verts = [v for v in bm.verts if not v.link_faces]
    if loose_verts:
        bmesh.ops.delete(bm, geom=loose_verts, context="VERTS")

    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    # Strip removed vertex groups so the exported FBX references only arm/hand bones.
    for vg in list(mesh_obj.vertex_groups):
        if vg.name not in kept_bone_names:
            mesh_obj.vertex_groups.remove(vg)

    return len(mesh.vertices), len(mesh.polygons)


def prune_armature_and_center(arm_obj, mesh_obj) -> tuple[list[str], Vector]:
    """Deletes non-arm bones, parents Clavicles under Root_FP_Arms, centers shoulder midpoint at origin."""
    bpy.context.view_layer.objects.active = arm_obj
    arm_obj.select_set(True)

    # Bake object transforms onto armature + mesh first? Preserve clean identity object transform
    # by computing world-space shoulder midpoint in Blender coordinates and shifting in armature/mesh space.
    bpy.ops.object.mode_set(mode="EDIT")
    edit_bones = arm_obj.data.edit_bones

    shoulder_l = edit_bones.get("Shoulder_L")
    shoulder_r = edit_bones.get("Shoulder_R")
    if shoulder_l is None or shoulder_r is None:
        raise RuntimeError("Shoulder_L or Shoulder_R bone missing in Characters.fbx")

    # Compute midpoint in world space, then convert offset into armature local space.
    world_mid = (arm_obj.matrix_world @ shoulder_l.head + arm_obj.matrix_world @ shoulder_r.head) * 0.5
    local_mid_arm = arm_obj.matrix_world.inverted() @ world_mid

    # Remove non-arm bones cleanly.
    bones_to_remove = [eb for eb in list(edit_bones) if not is_kept_arm_bone(eb.name)]
    for eb in bones_to_remove:
        edit_bones.remove(eb)

    # Create explicit root bone at origin (0,0,0) in shifted local space and parent clavicles to it.
    root_bone = edit_bones.new("Root_FP_Arms")
    root_bone.head = Vector((0.0, 0.0, 0.0))
    root_bone.tail = Vector((0.0, 0.0, 10.0))  # 0.1m along +Z (Blender up) at 0.01 FBX scale

    for eb in edit_bones:
        if eb == root_bone:
            continue
        eb.head -= local_mid_arm
        eb.tail -= local_mid_arm
        if eb.parent is None:
            eb.parent = root_bone
            eb.use_connect = False

    kept_names = sorted(eb.name for eb in edit_bones)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Shift mesh vertices identically using mesh local transform relative to world_mid.
    local_mid_mesh = mesh_obj.matrix_world.inverted() @ world_mid
    for v in mesh_obj.data.vertices:
        v.co -= local_mid_mesh
    mesh_obj.data.update()

    # Keep mesh parented to armature and reset location so both sit cleanly at origin.
    mesh_obj.parent = arm_obj
    mesh_obj.parent_type = "OBJECT"
    arm_obj.location = Vector((0.0, 0.0, 0.0))
    mesh_obj.location = Vector((0.0, 0.0, 0.0))

    arm_obj.name = "Root_FP_Arms"
    mesh_obj.name = "SM_SyntyArms_1P"

    # Clear any imported animation actions so VM_SyntyArms_Starter.fbx carries bind-pose only.
    if arm_obj.animation_data is not None:
        arm_obj.animation_data_clear()
    for action in list(bpy.data.actions):
        bpy.data.actions.remove(action)

    # Also drop third-party materials from the viewmodel mesh so Unity material assignment stays clean.
    mesh_obj.data.materials.clear()

    return kept_names, world_mid


def main() -> int:
    if not os.path.isfile(SOURCE_FBX):
        print(f"ERROR: Missing source FBX: {SOURCE_FBX}", file=sys.stderr)
        return 1

    os.makedirs(os.path.dirname(OUTPUT_FBX), exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SOURCE_FBX, automatic_bone_orientation=False)

    arm_obj, mesh_obj = find_armature_and_mesh()
    kept_bone_names = {b.name for b in arm_obj.data.bones if is_kept_arm_bone(b.name)}
    print(f"Imported Armature={arm_obj.name}, Scale={tuple(round(s, 4) for s in arm_obj.scale)}, KeptBones={len(kept_bone_names)}")

    vert_count, face_count = filter_arm_mesh_faces(mesh_obj, kept_bone_names)
    final_bones, world_mid = prune_armature_and_center(arm_obj, mesh_obj)

    print(
        f"Pruned Mesh={mesh_obj.name}: vertices={vert_count}, faces={face_count}, "
        f"shoulder_mid_world=({world_mid.x:.4f}, {world_mid.y:.4f}, {world_mid.z:.4f}), "
        f"final_bones={len(final_bones)}"
    )
    print("Kept bone chain:", ", ".join(final_bones))

    # Select only arm_obj and mesh_obj for export.
    bpy.ops.object.select_all(action="DESELECT")
    arm_obj.select_set(True)
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj

    bpy.ops.export_scene.fbx(
        filepath=OUTPUT_FBX,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        bake_anim=False,
        add_leaf_bones=False,
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
    )

    if not os.path.isfile(OUTPUT_FBX) or os.path.getsize(OUTPUT_FBX) < 1024:
        print(f"ERROR: Exported FBX missing or unexpectedly small: {OUTPUT_FBX}", file=sys.stderr)
        return 1

    print(f"SUCCESS: Exported {OUTPUT_FBX} ({os.path.getsize(OUTPUT_FBX)} bytes)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
