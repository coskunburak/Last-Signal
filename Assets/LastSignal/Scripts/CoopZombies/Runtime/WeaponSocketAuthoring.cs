using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Anatomical 1P/3P hand grip archetype used to select matching finger curl & thumb placement poses.
    /// </summary>
    public enum WeaponGripPoseType : byte
    {
        PistolTwoHanded = 0,
        RifleCClamp = 1,
        ShotgunPump = 2,
        MeleeOneHanded = 3
    }

    /// <summary>
    /// Standardized weapon socket contract for 1P ViewModel Two-Bone IK hand binding,
    /// magazine articulation, muzzle VFX, and ADS sight alignment.
    /// </summary>
    public sealed class WeaponSocketAuthoring : MonoBehaviour
    {
        [Header("Grip Pose Profile")]
        public WeaponGripPoseType GripPoseType = WeaponGripPoseType.RifleCClamp;

        [Header("Grip Sockets (1P Two-Bone IK Targets)")]
        public Transform RightHandGrip;
        public Transform LeftHandGrip;

        [Header("Optional Elbow Pole Hints")]
        public Transform RightElbowHint;
        public Transform LeftElbowHint;

        [Header("Weapon Mechanical & Sight Pivots")]
        public Transform MagazinePivot;
        public Transform Muzzle;
        public Transform AdsPivot;

        public bool HasValidHandSockets => RightHandGrip != null || LeftHandGrip != null;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            DrawSocketGizmo(RightHandGrip, Color.green, 0.014f, drawAxes: true);
            DrawSocketGizmo(LeftHandGrip, Color.cyan, 0.014f, drawAxes: true);
            DrawSocketGizmo(MagazinePivot, Color.yellow, 0.012f, drawAxes: false);
            DrawSocketGizmo(Muzzle, Color.red, 0.010f, drawForwardRay: true);
            DrawSocketGizmo(AdsPivot, Color.magenta, 0.008f, drawAxes: false);
            DrawSocketGizmo(RightElbowHint, Color.gray, 0.016f, drawAxes: false);
            DrawSocketGizmo(LeftElbowHint, Color.gray, 0.016f, drawAxes: false);
        }

        private static void DrawSocketGizmo(
            Transform socket,
            Color color,
            float radius,
            bool drawAxes = false,
            bool drawForwardRay = false)
        {
            if (socket == null)
                return;

            Vector3 pos = socket.position;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(pos, radius);

            if (drawAxes)
            {
                float axisLen = radius * 2.5f;
                Gizmos.color = Color.red;
                Gizmos.DrawLine(pos, pos + socket.right * axisLen);
                Gizmos.color = Color.green;
                Gizmos.DrawLine(pos, pos + socket.up * axisLen);
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(pos, pos + socket.forward * axisLen);
            }
            else if (drawForwardRay)
            {
                Gizmos.color = color;
                Gizmos.DrawLine(pos, pos + socket.forward * 0.08f);
            }
        }
#endif
    }
}
