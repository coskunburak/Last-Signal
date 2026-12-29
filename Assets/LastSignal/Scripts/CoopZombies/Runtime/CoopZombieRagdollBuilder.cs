using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Idempotent, deterministic 11-bone Humanoid/Synty ragdoll builder & collider classifier.
    /// Safe to run both at EditTime (prefab baking) and as a zero-manual-setup Runtime fallback.
    /// Keeps all ragdoll colliders disabled while zombies are alive so there is 0 steady-state
    /// PhysX overhead until ragdoll activation.
    /// </summary>
    public static class CoopZombieRagdollBuilder
    {
        public const int ExpectedBoneCount = 11;
        public const int EnemyHitRegionLayer = 8;
        public const int ZombieRagdollLayer = 9;
        public const int IgnoreRaycastLayer = 2;
        public const int ViewModelLayer = 29;
        public const int FirstPersonViewModelLayer = 30;
        public const int ThirdPersonLocalBodyLayer = 31;

        private static PhysicsMaterial _sharedRagdollMaterial;
        private static bool _layerMatrixConfigured;

        /// <summary>
        /// Ensures PhysX ignores inter-ragdoll collisions and hitbox fighting while letting
        /// ragdoll bones collide cleanly against level geometry, crates, walls, and floors.
        /// </summary>
        public static void EnsureRagdollLayerCollisions()
        {
            if (_layerMatrixConfigured)
                return;

            _layerMatrixConfigured = true;
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, ZombieRagdollLayer, true);
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, EnemyHitRegionLayer, true);
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, IgnoreRaycastLayer, true);
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, ViewModelLayer, true);
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, FirstPersonViewModelLayer, true);
            Physics.IgnoreLayerCollision(ZombieRagdollLayer, ThirdPersonLocalBodyLayer, true);
        }

        /// <summary>
        /// Returns true if this collider belongs to a zombie's PhysX ragdoll skeleton
        /// rather than an alive raycast hitbox (<see cref="CoopZombieHitbox"/>).
        /// </summary>
        public static bool IsRagdollCollider(Collider col)
        {
            if (col == null)
                return false;

            if (col.GetComponent<CoopZombieHitbox>() != null)
                return false;

            if (col.gameObject.layer == ZombieRagdollLayer)
                return true;

            Rigidbody rb = col.attachedRigidbody;
            return rb != null && col.transform == rb.transform && col.GetComponentInParent<CoopRegionalRagdollController>() != null;
        }

        /// <summary>
        /// Builds an 11-bone Synty/Humanoid ragdoll hierarchy if one is not already present,
        /// aligns colliders & joints with Synty local bone axes, and ensures hitboxes use EnemyHitRegion (layer 8).
        /// Skips safely on minimal dummy GameObjects without Humanoid/hips bones.
        /// </summary>
        public static bool EnsureRagdollRig(GameObject zombieRoot, out bool modified)
        {
            return EnsureRagdollRig(zombieRoot, out modified, forceReconfigure: false);
        }

        public static bool EnsureRagdollRig(GameObject zombieRoot, out bool modified, bool forceReconfigure)
        {
            modified = false;
            if (zombieRoot == null)
                return false;

            EnsureRagdollLayerCollisions();

            Animator anim = zombieRoot.GetComponentInChildren<Animator>(true);
            Transform hips = ResolveBone(anim, zombieRoot.transform, HumanBodyBones.Hips, "B-hips", "Hips", "hips");
            if (hips == null)
                return false;

            EnsureHitboxLayers(zombieRoot, ref modified);

            int existingRagdollBodies = CountSkeletonRigidbodies(zombieRoot);
            if (!forceReconfigure && existingRagdollBodies >= ExpectedBoneCount)
                return true;

            Transform root = zombieRoot.transform;
            Transform chest = ResolveBone(anim, root, HumanBodyBones.Chest, "B-chest", "B-spine", "Chest", "Spine2");
            if (chest == null)
                chest = ResolveBone(anim, root, HumanBodyBones.Spine, "B-spine", "Spine");
            Transform head = ResolveBone(anim, root, HumanBodyBones.Head, "B-head", "Head", "head");

            Transform upperArmL = ResolveBone(anim, root, HumanBodyBones.LeftUpperArm, "B-upper_arm.L", "UpperArm_L");
            Transform forearmL = ResolveBone(anim, root, HumanBodyBones.LeftLowerArm, "B-forearm.L", "Forearm_L");
            Transform upperArmR = ResolveBone(anim, root, HumanBodyBones.RightUpperArm, "B-upper_arm.R", "UpperArm_R");
            Transform forearmR = ResolveBone(anim, root, HumanBodyBones.RightLowerArm, "B-forearm.R", "Forearm_R");

            Transform thighL = ResolveBone(anim, root, HumanBodyBones.LeftUpperLeg, "B-thigh.L", "Thigh_L");
            Transform shinL = ResolveBone(anim, root, HumanBodyBones.LeftLowerLeg, "B-shin.L", "Shin_L");
            Transform thighR = ResolveBone(anim, root, HumanBodyBones.RightUpperLeg, "B-thigh.R", "Thigh_R");
            Transform shinR = ResolveBone(anim, root, HumanBodyBones.RightLowerLeg, "B-shin.R", "Shin_R");

            PhysicsMaterial mat = GetOrCreateRagdollMaterial();

            // 1. Hips (Root pelvic body) aligned in Synty local bone axes
            Rigidbody hipsRb = ConfigureBoneBox(
                root, hips, null, massKg: 18f,
                worldSize: new Vector3(0.30f, 0.20f, 0.22f),
                worldCenterOffset: new Vector3(0f, 0.04f, 0f),
                mat, isRoot: true, swing1: 0f, swing2: 0f, lowTwist: 0f, highTwist: 0f, ref modified);

            // 2. Chest (Pelvis -> Chest)
            Rigidbody chestRb = null;
            if (chest != null)
            {
                chestRb = ConfigureBoneBox(
                    root, chest, hipsRb, massKg: 20f,
                    worldSize: new Vector3(0.34f, 0.34f, 0.24f),
                    worldCenterOffset: new Vector3(0f, 0.14f, 0f),
                    mat, isRoot: false, swing1: 28f, swing2: 24f, lowTwist: -25f, highTwist: 25f, ref modified);
            }

            // 3. Head (Chest -> Head)
            Rigidbody headParent = chestRb != null ? chestRb : hipsRb;
            if (head != null)
            {
                Vector3 headCenterLocal = MapWorldOffsetToBoneLocal(root, head, new Vector3(0f, 0.10f, 0.01f));
                ConfigureBoneSphere(
                    root, head, headParent, massKg: 5.5f, radius: 0.135f, center: headCenterLocal,
                    mat, swing1: 35f, swing2: 28f, lowTwist: -30f, highTwist: 30f, ref modified);
            }

            // 4-7. Arms
            Rigidbody armParent = chestRb != null ? chestRb : hipsRb;
            if (upperArmL != null)
            {
                Rigidbody uL = ConfigureLimbCapsule(
                    root, upperArmL, armParent, massKg: 3.2f, radius: 0.068f, length: 0.30f, nextChild: forearmL,
                    mat, swing1: 75f, swing2: 55f, lowTwist: -40f, highTwist: 55f, ref modified);
                if (forearmL != null)
                {
                    ConfigureLimbCapsule(
                        root, forearmL, uL, massKg: 2.2f, radius: 0.056f, length: 0.28f, nextChild: null,
                        mat, swing1: 65f, swing2: 25f, lowTwist: -65f, highTwist: 15f, ref modified);
                }
            }

            if (upperArmR != null)
            {
                Rigidbody uR = ConfigureLimbCapsule(
                    root, upperArmR, armParent, massKg: 3.2f, radius: 0.068f, length: 0.30f, nextChild: forearmR,
                    mat, swing1: 75f, swing2: 55f, lowTwist: -40f, highTwist: 55f, ref modified);
                if (forearmR != null)
                {
                    ConfigureLimbCapsule(
                        root, forearmR, uR, massKg: 2.2f, radius: 0.056f, length: 0.28f, nextChild: null,
                        mat, swing1: 65f, swing2: 25f, lowTwist: -65f, highTwist: 15f, ref modified);
                }
            }

            // 8-11. Legs
            if (thighL != null)
            {
                Rigidbody tL = ConfigureLimbCapsule(
                    root, thighL, hipsRb, massKg: 7.5f, radius: 0.088f, length: 0.42f, nextChild: shinL,
                    mat, swing1: 55f, swing2: 38f, lowTwist: -45f, highTwist: 35f, ref modified);
                if (shinL != null)
                {
                    ConfigureLimbCapsule(
                        root, shinL, tL, massKg: 4.5f, radius: 0.070f, length: 0.40f, nextChild: null,
                        mat, swing1: 55f, swing2: 18f, lowTwist: -80f, highTwist: 10f, ref modified);
                }
            }

            if (thighR != null)
            {
                Rigidbody tR = ConfigureLimbCapsule(
                    root, thighR, hipsRb, massKg: 7.5f, radius: 0.088f, length: 0.42f, nextChild: shinR,
                    mat, swing1: 55f, swing2: 38f, lowTwist: -45f, highTwist: 35f, ref modified);
                if (shinR != null)
                {
                    ConfigureLimbCapsule(
                        root, shinR, tR, massKg: 4.5f, radius: 0.070f, length: 0.40f, nextChild: null,
                        mat, swing1: 55f, swing2: 18f, lowTwist: -80f, highTwist: 10f, ref modified);
                }
            }

            return CountSkeletonRigidbodies(zombieRoot) > 0;
        }

        private static void EnsureHitboxLayers(GameObject zombieRoot, ref bool modified)
        {
            CoopZombieHitbox[] hitboxes = zombieRoot.GetComponentsInChildren<CoopZombieHitbox>(true);
            for (int i = 0; i < hitboxes.Length; i++)
            {
                if (hitboxes[i] != null && hitboxes[i].gameObject.layer == 0)
                {
                    hitboxes[i].gameObject.layer = EnemyHitRegionLayer;
                    modified = true;
                }
            }
        }

        private static Vector3 MapWorldSizeToBoneLocal(Transform root, Transform bone, Vector3 worldSize)
        {
            Vector3 lRight = bone.InverseTransformDirection(root.right);
            Vector3 lUp = bone.InverseTransformDirection(root.up);
            Vector3 lFwd = bone.InverseTransformDirection(root.forward);
            return new Vector3(
                Mathf.Abs(lRight.x) * worldSize.x + Mathf.Abs(lUp.x) * worldSize.y + Mathf.Abs(lFwd.x) * worldSize.z,
                Mathf.Abs(lRight.y) * worldSize.x + Mathf.Abs(lUp.y) * worldSize.y + Mathf.Abs(lFwd.y) * worldSize.z,
                Mathf.Abs(lRight.z) * worldSize.x + Mathf.Abs(lUp.z) * worldSize.y + Mathf.Abs(lFwd.z) * worldSize.z);
        }

        private static Vector3 MapWorldOffsetToBoneLocal(Transform root, Transform bone, Vector3 worldOffset)
        {
            Vector3 worldVec = root.right * worldOffset.x + root.up * worldOffset.y + root.forward * worldOffset.z;
            return bone.InverseTransformDirection(worldVec);
        }

        private static int CountSkeletonRigidbodies(GameObject root)
        {
            Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
            int count = 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null && bodies[i].gameObject != root)
                    count++;
            }
            return count;
        }

        private static Rigidbody ConfigureBoneBox(
            Transform root,
            Transform bone,
            Rigidbody parentBody,
            float massKg,
            Vector3 worldSize,
            Vector3 worldCenterOffset,
            PhysicsMaterial mat,
            bool isRoot,
            float swing1,
            float swing2,
            float lowTwist,
            float highTwist,
            ref bool modified)
        {
            AssignRagdollLayerIfSafe(bone, ref modified);
            BoxCollider box = bone.GetComponent<BoxCollider>();
            if (box == null)
            {
                box = bone.gameObject.AddComponent<BoxCollider>();
                modified = true;
            }
            Vector3 mappedCenter = MapWorldOffsetToBoneLocal(root, bone, worldCenterOffset);
            Vector3 mappedSize = MapWorldSizeToBoneLocal(root, bone, worldSize);
            if (box.center != mappedCenter || box.size != mappedSize || box.isTrigger || box.sharedMaterial != mat)
            {
                box.center = mappedCenter;
                box.size = mappedSize;
                box.isTrigger = false;
                box.sharedMaterial = mat;
                modified = true;
            }
            box.enabled = false;

            Rigidbody rb = EnsureBoneRigidbody(bone, massKg, ref modified);
            if (!isRoot && parentBody != null)
            {
                Vector3 twistAxis = bone.InverseTransformDirection(root.right).normalized;
                Vector3 swingAxis = bone.InverseTransformDirection(root.forward).normalized;
                ConfigureCharacterJoint(
                    bone, parentBody, swing1, swing2, lowTwist, highTwist,
                    twistAxis, swingAxis, ref modified);
            }

            return rb;
        }

        private static Rigidbody ConfigureBoneSphere(
            Transform root,
            Transform bone,
            Rigidbody parentBody,
            float massKg,
            float radius,
            Vector3 center,
            PhysicsMaterial mat,
            float swing1,
            float swing2,
            float lowTwist,
            float highTwist,
            ref bool modified)
        {
            AssignRagdollLayerIfSafe(bone, ref modified);
            SphereCollider sphere = bone.GetComponent<SphereCollider>();
            if (sphere == null)
            {
                sphere = bone.gameObject.AddComponent<SphereCollider>();
                modified = true;
            }
            if (sphere.center != center || !Mathf.Approximately(sphere.radius, radius) || sphere.isTrigger || sphere.sharedMaterial != mat)
            {
                sphere.center = center;
                sphere.radius = radius;
                sphere.isTrigger = false;
                sphere.sharedMaterial = mat;
                modified = true;
            }
            sphere.enabled = false;

            Rigidbody rb = EnsureBoneRigidbody(bone, massKg, ref modified);
            if (parentBody != null)
            {
                Vector3 twistAxis = bone.InverseTransformDirection(root.right).normalized;
                Vector3 swingAxis = bone.InverseTransformDirection(root.forward).normalized;
                ConfigureCharacterJoint(
                    bone, parentBody, swing1, swing2, lowTwist, highTwist,
                    twistAxis, swingAxis, ref modified);
            }

            return rb;
        }

        private static Rigidbody ConfigureLimbCapsule(
            Transform root,
            Transform bone,
            Rigidbody parentBody,
            float massKg,
            float radius,
            float length,
            Transform nextChild,
            PhysicsMaterial mat,
            float swing1,
            float swing2,
            float lowTwist,
            float highTwist,
            ref bool modified)
        {
            AssignRagdollLayerIfSafe(bone, ref modified);

            int axis = 1; // default Y
            float resolvedHeight = length;
            Vector3 center = new Vector3(0f, length * 0.45f, 0f);

            if (nextChild != null)
            {
                Vector3 localNext = bone.InverseTransformPoint(nextChild.position);
                float ax = Mathf.Abs(localNext.x);
                float ay = Mathf.Abs(localNext.y);
                float az = Mathf.Abs(localNext.z);

                if (ax >= ay && ax >= az)
                    axis = 0;
                else if (az >= ax && az >= ay)
                    axis = 2;
                else
                    axis = 1;

                float mag = localNext.magnitude;
                if (mag > 0.08f && mag < 0.85f)
                    resolvedHeight = mag;
                center = localNext * 0.5f;
            }
            else if (bone.childCount > 0)
            {
                Transform firstChild = bone.GetChild(0);
                Vector3 localChild = bone.InverseTransformPoint(firstChild.position);
                float mag = localChild.magnitude;
                if (mag > 0.08f && mag < 0.85f)
                {
                    float ax = Mathf.Abs(localChild.x);
                    float ay = Mathf.Abs(localChild.y);
                    float az = Mathf.Abs(localChild.z);
                    axis = (ax >= ay && ax >= az) ? 0 : (az >= ax && az >= ay ? 2 : 1);
                    resolvedHeight = mag;
                    center = localChild * 0.5f;
                }
            }

            CapsuleCollider cap = bone.GetComponent<CapsuleCollider>();
            if (cap == null)
            {
                cap = bone.gameObject.AddComponent<CapsuleCollider>();
                modified = true;
            }
            float targetHeight = Mathf.Max(resolvedHeight, radius * 2.2f);
            if (cap.direction != axis || !Mathf.Approximately(cap.radius, radius) || !Mathf.Approximately(cap.height, targetHeight) || cap.center != center || cap.isTrigger || cap.sharedMaterial != mat)
            {
                cap.direction = axis;
                cap.radius = radius;
                cap.height = targetHeight;
                cap.center = center;
                cap.isTrigger = false;
                cap.sharedMaterial = mat;
                modified = true;
            }
            cap.enabled = false;

            Rigidbody rb = EnsureBoneRigidbody(bone, massKg, ref modified);
            if (parentBody != null)
            {
                Vector3 twistAxis = bone.InverseTransformDirection(root.right).normalized;
                Vector3 swingAxis = bone.InverseTransformDirection(root.forward).normalized;
                ConfigureCharacterJoint(
                    bone, parentBody, swing1, swing2, lowTwist, highTwist,
                    twistAxis, swingAxis, ref modified);
            }

            return rb;
        }

        private static Rigidbody EnsureBoneRigidbody(Transform bone, float massKg, ref bool modified)
        {
            Rigidbody rb = bone.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = bone.gameObject.AddComponent<Rigidbody>();
                modified = true;
            }

            rb.mass = Mathf.Max(0.5f, massKg);
            rb.linearDamping = 0.35f;
            rb.angularDamping = 0.90f;
            rb.useGravity = true;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            return rb;
        }

        private static void ConfigureCharacterJoint(
            Transform bone,
            Rigidbody parentBody,
            float swing1,
            float swing2,
            float lowTwist,
            float highTwist,
            Vector3 twistAxis,
            Vector3 swingAxis,
            ref bool modified)
        {
            CharacterJoint joint = bone.GetComponent<CharacterJoint>();
            if (joint == null)
            {
                joint = bone.gameObject.AddComponent<CharacterJoint>();
                modified = true;
            }

            joint.connectedBody = parentBody;
            joint.axis = twistAxis;
            joint.swingAxis = swingAxis;
            joint.enableProjection = true;
            joint.projectionDistance = 0.08f;
            joint.projectionAngle = 12f;
            joint.enableCollision = false;

            SoftJointLimit low = joint.lowTwistLimit;
            low.limit = lowTwist;
            joint.lowTwistLimit = low;

            SoftJointLimit high = joint.highTwistLimit;
            high.limit = highTwist;
            joint.highTwistLimit = high;

            SoftJointLimit s1 = joint.swing1Limit;
            s1.limit = swing1;
            joint.swing1Limit = s1;

            SoftJointLimit s2 = joint.swing2Limit;
            s2.limit = swing2;
            joint.swing2Limit = s2;
        }

        private static void AssignRagdollLayerIfSafe(Transform bone, ref bool modified)
        {
            // Never overwrite an EnemyHitRegion collider object's layer if a hitbox shares the bone
            if (bone.GetComponent<CoopZombieHitbox>() != null)
                return;

            if (bone.gameObject.layer != ZombieRagdollLayer)
            {
                bone.gameObject.layer = ZombieRagdollLayer;
                modified = true;
            }
        }

        private static Transform ResolveBone(
            Animator anim,
            Transform root,
            HumanBodyBones humanBone,
            params string[] fallbackNames)
        {
            if (anim != null && anim.isHuman)
            {
                Transform t = anim.GetBoneTransform(humanBone);
                if (t != null)
                    return t;
            }

            if (root == null || fallbackNames == null)
                return null;

            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int f = 0; f < fallbackNames.Length; f++)
            {
                string target = fallbackNames[f];
                for (int i = 0; i < all.Length; i++)
                {
                    if (string.Equals(all[i].name, target, StringComparison.OrdinalIgnoreCase))
                        return all[i];
                }
            }

            return null;
        }

        public static PhysicsMaterial GetOrCreateRagdollMaterial()
        {
            if (_sharedRagdollMaterial != null)
                return _sharedRagdollMaterial;

            _sharedRagdollMaterial = new PhysicsMaterial("ZombieRagdollPhysMat")
            {
                dynamicFriction = 0.65f,
                staticFriction = 0.72f,
                bounciness = 0.14f,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            return _sharedRagdollMaterial;
        }
    }
}
