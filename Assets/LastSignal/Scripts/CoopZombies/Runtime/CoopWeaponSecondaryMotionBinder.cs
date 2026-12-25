using System;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;

namespace LastSignal.CoopZombies.Runtime
{
    public enum SecondaryMotionProfileKind : byte
    {
        WeaponCharm = 0,
        WeaponSling = 1,
        ZombieCloth = 2,
        ZombieChain = 3
    }

    [Serializable]
    public struct SecondaryMotionProfile
    {
        public float Stiffness;
        public float Damping;
        public float GravityScale;
        public float MaxAngleDegrees;
        public float InertiaScale;

        public static SecondaryMotionProfile CreatePreset(SecondaryMotionProfileKind kind)
        {
            switch (kind)
            {
                case SecondaryMotionProfileKind.WeaponSling:
                    return new SecondaryMotionProfile
                    {
                        Stiffness = 28f,
                        Damping = 7.5f,
                        GravityScale = 1.0f,
                        MaxAngleDegrees = 22f,
                        InertiaScale = 0.85f
                    };
                case SecondaryMotionProfileKind.ZombieCloth:
                    return new SecondaryMotionProfile
                    {
                        Stiffness = 22f,
                        Damping = 6.5f,
                        GravityScale = 1.1f,
                        MaxAngleDegrees = 28f,
                        InertiaScale = 0.95f
                    };
                case SecondaryMotionProfileKind.ZombieChain:
                    return new SecondaryMotionProfile
                    {
                        Stiffness = 38f,
                        Damping = 8.5f,
                        GravityScale = 1.25f,
                        MaxAngleDegrees = 32f,
                        InertiaScale = 1.05f
                    };
                case SecondaryMotionProfileKind.WeaponCharm:
                default:
                    return new SecondaryMotionProfile
                    {
                        Stiffness = 34f,
                        Damping = 7.0f,
                        GravityScale = 1.15f,
                        MaxAngleDegrees = 30f,
                        InertiaScale = 1.10f
                    };
            }
        }
    }

    public sealed class CoopWeaponSecondaryMotionBinder : MonoBehaviour
    {
        private struct SecondaryMotionNodeState
        {
            public Vector3 PrevWorldPosition;
            public Vector3 SwayVelocity;
            public Vector3 SwayOffset;
            public Quaternion RestLocalRotation;
            public float Stiffness;
            public float Damping;
            public float GravityScale;
            public float MaxAngleDegrees;
            public float InertiaScale;
            public byte Initialized;
        }

        private struct SecondaryMotionVerletJob : IJobParallelForTransform
        {
            public NativeArray<SecondaryMotionNodeState> Nodes;
            public float DeltaTime;
            public Vector3 Gravity;

            public void Execute(int index, TransformAccess transform)
            {
                SecondaryMotionNodeState state = Nodes[index];
                Vector3 pos = transform.position;

                if (state.Initialized == 0)
                {
                    state.PrevWorldPosition = pos;
                    state.Initialized = 1;
                    transform.localRotation = state.RestLocalRotation;
                    Nodes[index] = state;
                    return;
                }

                float safeDt = DeltaTime > 0.0001f ? DeltaTime : 0.0001f;
                Vector3 worldDelta = pos - state.PrevWorldPosition;
                state.PrevWorldPosition = pos;

                Vector3 inertiaAccel = (-worldDelta / safeDt) * state.InertiaScale;
                Vector3 gravityPull = Gravity * (state.GravityScale * 0.1f);
                Vector3 springAccel = -state.SwayOffset * state.Stiffness;
                Vector3 totalAccel = inertiaAccel + gravityPull + springAccel;

                state.SwayVelocity += totalAccel * safeDt;
                float dampingFactor = Mathf.Exp(-state.Damping * safeDt);
                state.SwayVelocity *= dampingFactor;
                state.SwayOffset += state.SwayVelocity * safeDt;

                float maxSway = Mathf.Max(0.05f, state.MaxAngleDegrees * 0.02f);
                state.SwayOffset = Vector3.ClampMagnitude(state.SwayOffset, maxSway);

                float pitchDeg = Mathf.Clamp(state.SwayOffset.z * 57.29578f, -state.MaxAngleDegrees, state.MaxAngleDegrees);
                float rollDeg = Mathf.Clamp(-state.SwayOffset.x * 57.29578f, -state.MaxAngleDegrees, state.MaxAngleDegrees);
                float yawDeg = Mathf.Clamp(state.SwayOffset.y * 28.64789f, -state.MaxAngleDegrees * 0.5f, state.MaxAngleDegrees * 0.5f);

                transform.localRotation = state.RestLocalRotation * Quaternion.Euler(pitchDeg, yawDeg, rollDeg);
                Nodes[index] = state;
            }
        }

        private static readonly string[] ExcludedBoneTokens =
        {
            "muzzle",
            "barrel",
            "sight",
            "optic",
            "scope",
            "iron",
            "aim",
            "ads",
            "camera",
            "reticle",
            "receiver",
            "trigger",
            "grip"
        };

        private static readonly string[] AutoIncludeTokens =
        {
            "charm",
            "sling",
            "cloth",
            "coat",
            "chain",
            "strap",
            "tag",
            "tassel"
        };

        private NativeArray<SecondaryMotionNodeState> _nodes;
        private TransformAccessArray _transformAccessArray;
        private int _boundCount;
        private int _rejectedCount;
        private bool _buffersAllocated;

        public int BoundBoneCount => _boundCount;
        public int RejectedBoneCount => _rejectedCount;
        public bool HasActiveJobBuffers => _buffersAllocated;

        private void LateUpdate()
        {
            TickSecondaryMotion(Time.deltaTime);
        }

        private void OnDestroy()
        {
            DisposeNativeBuffers();
        }

        public static bool IsExcludedBoneName(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
                return true;

            for (int i = 0; i < ExcludedBoneTokens.Length; i++)
            {
                if (boneName.IndexOf(ExcludedBoneTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        public int BindTransforms(Transform[] candidates, SecondaryMotionProfileKind presetKind)
        {
            return BindTransforms(candidates, SecondaryMotionProfile.CreatePreset(presetKind));
        }

        public int BindTransforms(Transform[] candidates, SecondaryMotionProfile profile)
        {
            DisposeNativeBuffers();

            if (candidates == null || candidates.Length == 0)
            {
                _boundCount = 0;
                _rejectedCount = 0;
                return 0;
            }

            int validCount = 0;
            int rejected = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                Transform t = candidates[i];
                if (t == null)
                    continue;

                if (IsExcludedBoneName(t.name))
                {
                    rejected++;
                    continue;
                }

                validCount++;
            }

            _rejectedCount = rejected;
            _boundCount = validCount;
            if (validCount == 0)
                return 0;

            _nodes = new NativeArray<SecondaryMotionNodeState>(validCount, Allocator.Persistent);
            _transformAccessArray = new TransformAccessArray(validCount);

            int writeIndex = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                Transform t = candidates[i];
                if (t == null || IsExcludedBoneName(t.name))
                    continue;

                _transformAccessArray.Add(t);
                _nodes[writeIndex] = new SecondaryMotionNodeState
                {
                    PrevWorldPosition = t.position,
                    SwayVelocity = Vector3.zero,
                    SwayOffset = Vector3.zero,
                    RestLocalRotation = t.localRotation,
                    Stiffness = Mathf.Max(1f, profile.Stiffness),
                    Damping = Mathf.Max(0.5f, profile.Damping),
                    GravityScale = Mathf.Max(0f, profile.GravityScale),
                    MaxAngleDegrees = Mathf.Clamp(profile.MaxAngleDegrees, 1f, 60f),
                    InertiaScale = Mathf.Max(0f, profile.InertiaScale),
                    Initialized = 1
                };
                writeIndex++;
            }

            _buffersAllocated = true;
            return _boundCount;
        }

        public int AutoBindByKeywords(Transform root, SecondaryMotionProfileKind kind)
        {
            if (root == null)
                return 0;

            Transform[] allTransforms = root.GetComponentsInChildren<Transform>(true);
            int matchCount = 0;
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || t == root || IsExcludedBoneName(t.name))
                    continue;

                if (MatchesSecondaryKeyword(t.name))
                    matchCount++;
            }

            if (matchCount == 0)
            {
                DisposeNativeBuffers();
                _boundCount = 0;
                _rejectedCount = 0;
                return 0;
            }

            Transform[] matched = new Transform[matchCount];
            int idx = 0;
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || t == root || IsExcludedBoneName(t.name))
                    continue;

                if (MatchesSecondaryKeyword(t.name))
                    matched[idx++] = t;
            }

            return BindTransforms(matched, kind);
        }

        public void TickSecondaryMotion(float deltaTime)
        {
            if (!_buffersAllocated || _boundCount == 0 || deltaTime <= 0f)
                return;

            SecondaryMotionVerletJob job = new SecondaryMotionVerletJob
            {
                Nodes = _nodes,
                DeltaTime = deltaTime,
                Gravity = Physics.gravity
            };

            JobHandle handle = job.Schedule(_transformAccessArray);
            handle.Complete();
        }

        public void DisposeNativeBuffers()
        {
            if (_nodes.IsCreated)
                _nodes.Dispose();

            if (_transformAccessArray.isCreated)
                _transformAccessArray.Dispose();

            _buffersAllocated = false;
            _boundCount = 0;
        }

        private static bool MatchesSecondaryKeyword(string boneName)
        {
            for (int i = 0; i < AutoIncludeTokens.Length; i++)
            {
                if (boneName.IndexOf(AutoIncludeTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }
    }
}
