#!/usr/bin/env python3
"""Extracts 100% Synty POLYGON first-person arms from Characters.fbx into VM_SyntyArms_Starter.fbx.

Strictly reads Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx without writing inside
Assets/ThirdParty/. Keeps Character_Male_Face_01 arm/hand/finger geometry only (deleting torso,
head, pelvis, legs, female & hair meshes), preserves Root -> Spine_03 -> Clavicle_L/R ->
Shoulder_L/R -> Elbow_L/R -> Hand_L/R + finger bones, and normalizes the root origin so the
shoulder midpoint sits at (0, 0, 0) facing +Z.
"""

from __future__ import annotations

import os
import sys
import bpy
import bmesh
from mathutils import Vector


REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOURCE_FBX = os.path.join(
    REPO_ROOT, "Assets", "ThirdParty", "Synty", "PolygonStarter", "Models", "Characters.fbx"
)
OUTPUT_FBX = os.path.join(
    REPO_ROOT, "Assets", "LastSignal", "Art", "ViewModels", "VM_SyntyArms_Starter.fbx"
)

PREFERRED_MESH_NAME = "Character_Male_Face_01"
STRUCTURAL_BONES = ("Root", "Spine_03")
ARM_SKIN_BONE_PREFIXES = (
    "Clavicle_",
    "Shoulder_",
    "Elbow_",
    "Hand_",
    "Thumb_",
    "IndexFinger_",
    "Finger_",
)


def is_arm_skin_bone(name: str) -> bool:
    return any(name.startswith(prefix) for prefix in ARM_SKIN_BONE_PREFIXES)


def is_kept_armature_bone(name: str) -> bool:
    return name in STRUCTURAL_BONES or is_arm_skin_bone(name)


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
        raise RuntimeError(f"Target mesh '{PREFERRED_MESH_NAME}' not found in Characters.fbx")

    for obj in extra_objects:
        bpy.data.objects.remove(obj, do_unlink=True)

    return arm_obj, target_mesh


def filter_arm_mesh_faces(mesh_obj, arm_skin_bone_names: set[str]) -> tuple[int, int]:
    """Keeps only faces belonging to arm/hand/finger vertex groups so zero torso/head blocks 1P camera."""
    mesh = mesh_obj.data
    kept_group_indices = {
        vg.index for vg in mesh_obj.vertex_groups if vg.name in arm_skin_bone_names
    }
    if not kept_group_indices:
        raise RuntimeError("No arm/hand vertex groups found on target mesh")

    kept_vertex_indices = set()
    for v in mesh.vertices:
        arm_weight = 0.0
        other_weight = 0.0
        for g in v.groups:
            if g.group in kept_group_indices:
                arm_weight += g.weight
            else:
                other_weight += g.weight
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

    # Keep only vertex groups corresponding to kept armature bones.
    for vg in list(mesh_obj.vertex_groups):
        if vg.name not in arm_skin_bone_names:
            mesh_obj.vertex_groups.remove(vg)

    return len(mesh.vertices), len(mesh.polygons)


def prune_armature_and_center(arm_obj, mesh_obj) -> tuple[list[str], Vector]:
    """Preserves Root -> Spine_03 -> Clavicle_L/R -> Shoulder_L/R -> Elbow_L/R -> Hand_L/R and centers origin."""
    bpy.context.view_layer.objects.active = arm_obj
    arm_obj.select_set(True)

    bpy.ops.object.mode_set(mode="EDIT")
    edit_bones = arm_obj.data.edit_bones

    shoulder_l = edit_bones.get("Shoulder_L")
    shoulder_r = edit_bones.get("Shoulder_R")
    if shoulder_l is None or shoulder_r is None:
        raise RuntimeError("Shoulder_L or Shoulder_R bone missing in Characters.fbx")

    world_mid = (arm_obj.matrix_world @ shoulder_l.head + arm_obj.matrix_world @ shoulder_r.head) * 0.5
    local_mid_arm = arm_obj.matrix_world.inverted() @ world_mid

    # Remove non-kept bones cleanly.
    bones_to_remove = [eb for eb in list(edit_bones) if not is_kept_armature_bone(eb.name)]
    for eb in bones_to_remove:
        edit_bones.remove(eb)

    root_eb = edit_bones.get("Root")
    if root_eb is None:
        root_eb = edit_bones.new("Root")
        root_eb.head = Vector((0.0, 0.0, 0.0))
        root_eb.tail = Vector((0.0, 0.0, 10.0))

    spine03_eb = edit_bones.get("Spine_03")
    if spine03_eb is not None:
        spine03_eb.parent = root_eb
        spine03_eb.use_connect = False

    # Shift all bones so shoulder midpoint sits exactly at (0, 0, 0) in object space.
    for eb in edit_bones:
        if eb == root_eb:
            eb.head = Vector((0.0, 0.0, 0.0))
            eb.tail = Vector((0.0, 0.0, 10.0))
            continue
        eb.head -= local_mid_arm
        eb.tail -= local_mid_arm
        if eb.parent is None:
            eb.parent = spine03_eb if spine03_eb is not None else root_eb
            eb.use_connect = False

    kept_names = sorted(eb.name for eb in edit_bones)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Shift mesh vertices identically relative to world_mid.
    local_mid_mesh = mesh_obj.matrix_world.inverted() @ world_mid
    for v in mesh_obj.data.vertices:
        v.co -= local_mid_mesh
    mesh_obj.data.update()

    mesh_obj.parent = arm_obj
    mesh_obj.parent_type = "OBJECT"
    arm_obj.location = Vector((0.0, 0.0, 0.0))
    mesh_obj.location = Vector((0.0, 0.0, 0.0))

    arm_obj.name = "FP_SyntyArmsRoot"
    mesh_obj.name = "SM_SyntyArms_1P"

    if arm_obj.animation_data is not None:
        arm_obj.animation_data_clear()
    for action in list(bpy.data.actions):
        bpy.data.actions.remove(action)

    # Clear embedded materials so Unity ModelImporter uses materialImportMode = None
    # and assigns the Synty URP Lit material via CoopPolygonThemeCatalog.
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
    arm_skin_bone_names = {b.name for b in arm_obj.data.bones if is_arm_skin_bone(b.name)}
    print(
        f"Imported Armature={arm_obj.name}, Scale={tuple(round(s, 4) for s in arm_obj.scale)}, "
        f"ArmSkinBones={len(arm_skin_bone_names)}"
    )

    vert_count, face_count = filter_arm_mesh_faces(mesh_obj, arm_skin_bone_names)
    final_bones, world_mid = prune_armature_and_center(arm_obj, mesh_obj)

    if vert_count <= 0 or face_count <= 0 or len(final_bones) < 10:
        print(
            f"ERROR: Invalid extracted geometry/armature (verts={vert_count}, faces={face_count}, bones={len(final_bones)})",
            file=sys.stderr,
        )
        return 1

    print(
        f"Extracted Mesh={mesh_obj.name}: vertices={vert_count}, faces={face_count}, "
        f"shoulder_mid_world=({world_mid.x:.4f}, {world_mid.y:.4f}, {world_mid.z:.4f}), "
        f"final_bones={len(final_bones)}"
    )
    print("Preserved bones:", ", ".join(final_bones))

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
        apply_scale_options="FBX_SCALE_ALL",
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
