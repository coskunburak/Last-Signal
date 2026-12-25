#!/usr/bin/env python3
"""
S-CHAR-07 Headless Blender (bpy) Tactical Pose Authoring Pipeline for Project Last Signal.

Usage (from repository root):
    blender --background --python Tools/Blender/build_tactical_poses_and_weapons.py

Rules:
    - Reads Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx STRICTLY READ-ONLY.
    - Never writes into Assets/ThirdParty/.
    - Exports Unity Humanoid-compatible armature FBX clips into Assets/LastSignal/Art/Animations/Tactical3P/:
        * Anim_TP_Pistol_HighReady.fbx
        * Anim_TP_Pistol_ADS.fbx
        * Anim_TP_LongGun_HighReady.fbx
        * Anim_TP_LongGun_ADS.fbx
        * Anim_TP_Crouch_Base.fbx
"""
import math
import os
import sys
from pathlib import Path

try:
    import bpy
    from mathutils import Euler
except ImportError:
    print(
        "[S-CHAR-07] ERROR: This script must be run inside Blender (`blender --background --python ...`). "
        "Fallback: use Unity menu 'Last Signal/Character Rig/Generate Humanoid Tactical Clips'.",
        file=sys.stderr,
    )
    sys.exit(2)


REPO_ROOT = Path(__file__).resolve().parents[2]
SOURCE_CHARACTER_FBX = REPO_ROOT / "Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx"
OUTPUT_DIR = REPO_ROOT / "Assets/LastSignal/Art/Animations/Tactical3P"
FPS = 30
FRAME_START = 1
FRAME_END = 24

# Exact Synty Starter Pack bone names verified from Characters.fbx.meta
SYNTY_BONES = (
    "Hips",
    "Spine_01",
    "Spine_02",
    "Spine_03",
    "Neck",
    "Head",
    "Clavicle_L",
    "Shoulder_L",
    "Elbow_L",
    "Hand_L",
    "Clavicle_R",
    "Shoulder_R",
    "Elbow_R",
    "Hand_R",
    "UpperLeg_L",
    "LowerLeg_L",
    "Ankle_L",
    "UpperLeg_R",
    "LowerLeg_R",
    "Ankle_R",
)

# Pose specs: bone -> (rx_deg, ry_deg, rz_deg) in XYZ Euler local pose space
POSE_PRESETS = {
    "Anim_TP_Pistol_HighReady": {
        "hips_z_offset": 0.0,
        "bones": {
            "Spine_01": (4.0, -6.0, 0.0),
            "Spine_02": (5.0, -8.0, 0.0),
            "Spine_03": (3.0, -6.0, 0.0),
            "Head": (-6.0, 18.0, 0.0),
            "Clavicle_R": (0.0, -10.0, -8.0),
            "Shoulder_R": (-52.0, 18.0, -32.0),
            "Elbow_R": (-68.0, 0.0, 0.0),
            "Hand_R": (8.0, -12.0, -10.0),
            "Clavicle_L": (0.0, 14.0, 8.0),
            "Shoulder_L": (-56.0, -24.0, 34.0),
            "Elbow_L": (-74.0, 0.0, 0.0),
            "Hand_L": (10.0, 14.0, 12.0),
        },
        "breathe_spine": 1.2,
    },
    "Anim_TP_Pistol_ADS": {
        "hips_z_offset": -0.02,
        "bones": {
            "Spine_01": (6.0, -4.0, 0.0),
            "Spine_02": (7.0, -6.0, 0.0),
            "Spine_03": (4.0, -4.0, 0.0),
            "Head": (-8.0, 14.0, 0.0),
            "Clavicle_R": (0.0, -14.0, -6.0),
            "Shoulder_R": (-68.0, 22.0, -26.0),
            "Elbow_R": (-38.0, 0.0, 0.0),
            "Hand_R": (6.0, -8.0, -6.0),
            "Clavicle_L": (0.0, 18.0, 6.0),
            "Shoulder_L": (-70.0, -26.0, 28.0),
            "Elbow_L": (-42.0, 0.0, 0.0),
            "Hand_L": (8.0, 10.0, 10.0),
        },
        "breathe_spine": 0.6,
    },
    "Anim_TP_LongGun_HighReady": {
        "hips_z_offset": -0.01,
        "bones": {
            "Spine_01": (6.0, -12.0, 0.0),
            "Spine_02": (6.0, -14.0, 0.0),
            "Spine_03": (4.0, -10.0, 0.0),
            "Head": (-8.0, 32.0, 0.0),
            "Clavicle_R": (0.0, -16.0, -10.0),
            "Shoulder_R": (-42.0, 26.0, -46.0),
            "Elbow_R": (-88.0, 0.0, 0.0),
            "Hand_R": (10.0, -14.0, -12.0),
            "Clavicle_L": (0.0, 22.0, 10.0),
            "Shoulder_L": (-54.0, -34.0, 42.0),
            "Elbow_L": (-76.0, 0.0, 0.0),
            "Hand_L": (14.0, 18.0, 18.0),
        },
        "breathe_spine": 1.1,
    },
    "Anim_TP_LongGun_ADS": {
        "hips_z_offset": -0.03,
        "bones": {
            "Spine_01": (8.0, -10.0, 0.0),
            "Spine_02": (8.0, -12.0, 0.0),
            "Spine_03": (5.0, -8.0, 0.0),
            "Head": (-10.0, 28.0, 4.0),
            "Clavicle_R": (0.0, -18.0, -8.0),
            "Shoulder_R": (-56.0, 28.0, -42.0),
            "Elbow_R": (-94.0, 0.0, 0.0),
            "Hand_R": (8.0, -12.0, -10.0),
            "Clavicle_L": (0.0, 24.0, 8.0),
            "Shoulder_L": (-64.0, -38.0, 38.0),
            "Elbow_L": (-64.0, 0.0, 0.0),
            "Hand_L": (16.0, 20.0, 22.0),
        },
        "breathe_spine": 0.5,
    },
    "Anim_TP_Crouch_Base": {
        "hips_z_offset": -0.38,
        "bones": {
            "Hips": (8.0, 0.0, 0.0),
            "Spine_01": (12.0, -8.0, 0.0),
            "Spine_02": (10.0, -8.0, 0.0),
            "Spine_03": (6.0, -6.0, 0.0),
            "Head": (-22.0, 18.0, 0.0),
            "UpperLeg_L": (-68.0, 8.0, 0.0),
            "LowerLeg_L": (108.0, 0.0, 0.0),
            "Ankle_L": (-34.0, 0.0, 0.0),
            "UpperLeg_R": (-52.0, -10.0, 0.0),
            "LowerLeg_R": (96.0, 0.0, 0.0),
            "Ankle_R": (-28.0, 0.0, 0.0),
            "Clavicle_R": (0.0, -14.0, -8.0),
            "Shoulder_R": (-48.0, 20.0, -38.0),
            "Elbow_R": (-82.0, 0.0, 0.0),
            "Clavicle_L": (0.0, 18.0, 8.0),
            "Shoulder_L": (-54.0, -28.0, 36.0),
            "Elbow_L": (-74.0, 0.0, 0.0),
        },
        "breathe_spine": 1.0,
    },
}


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    bpy.context.scene.frame_start = FRAME_START
    bpy.context.scene.frame_end = FRAME_END


def import_synty_armature():
    if not SOURCE_CHARACTER_FBX.is_file():
        raise FileNotFoundError(f"Missing read-only Synty FBX: {SOURCE_CHARACTER_FBX}")

    bpy.ops.import_scene.fbx(filepath=str(SOURCE_CHARACTER_FBX), automatic_bone_orientation=True)
    armatures = [obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE"]
    if not armatures:
        raise RuntimeError(f"No Armature found inside {SOURCE_CHARACTER_FBX}")

    armature = armatures[0]
    missing = [b for b in SYNTY_BONES if b not in armature.pose.bones]
    if missing:
        print(f"[S-CHAR-07] Warning: missing expected bones: {missing}")

    # Strip imported meshes for lightweight animation-only FBX export
    for obj in list(bpy.context.scene.objects):
        if obj.type != "ARMATURE":
            bpy.data.objects.remove(obj, do_unlink=True)

    return armature


def clear_pose_and_action(armature):
    if armature.animation_data is None:
        armature.animation_data_create()
    armature.animation_data.action = None
    for pb in armature.pose.bones:
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)


def apply_and_bake_preset(armature, clip_name, preset):
    clear_pose_and_action(armature)
    action = bpy.data.actions.new(name=clip_name)
    armature.animation_data.action = action

    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="POSE")

    bone_angles = preset["bones"]
    hips_z = preset.get("hips_z_offset", 0.0)
    breathe_deg = preset.get("breathe_spine", 0.8)

    for frame in range(FRAME_START, FRAME_END + 1):
        bpy.context.scene.frame_set(frame)
        phase = ((frame - FRAME_START) / float(FRAME_END - FRAME_START)) * 2.0 * math.pi
        breathe = math.sin(phase) * breathe_deg

        if "Hips" in armature.pose.bones and abs(hips_z) > 1e-5:
            hips_pb = armature.pose.bones["Hips"]
            hips_pb.location = (0.0, 0.0, hips_z)
            hips_pb.keyframe_insert(data_path="location", frame=frame)

        for bone_name, deg_xyz in bone_angles.items():
            if bone_name not in armature.pose.bones:
                continue
            pb = armature.pose.bones[bone_name]
            rx, ry, rz = deg_xyz
            if bone_name in ("Spine_02", "Spine_03"):
                rx += breathe * 0.5
            pb.rotation_euler = Euler(
                (math.radians(rx), math.radians(ry), math.radians(rz)),
                "XYZ",
            )
            pb.keyframe_insert(data_path="rotation_euler", frame=frame)

    bpy.ops.object.mode_set(mode="OBJECT")

    out_path = OUTPUT_DIR / f"{clip_name}.fbx"
    bpy.ops.object.select_all(action="DESELECT")
    armature.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=True,
        object_types={"ARMATURE"},
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0.0,
    )
    print(f"[S-CHAR-07] Exported {out_path}")


def main():
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    reset_scene()
    armature = import_synty_armature()
    for clip_name, preset in POSE_PRESETS.items():
        apply_and_bake_preset(armature, clip_name, preset)
    print(f"[S-CHAR-07] Successfully exported {len(POSE_PRESETS)} tactical Humanoid FBX clips to {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
