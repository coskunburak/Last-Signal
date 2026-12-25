using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Canonical 4-Socket Weapon Standard (S-CHAR-07):
    /// Exposes Grip_R, Grip_L, Muzzle, and FlashlightSocket (+Z barrel forward, +Y top rail up, Scale = (1,1,1))
    /// across both 1P ViewModels and 3P world weapons resolved via CoopPolygonThemeCatalog (D-001).
    /// Preserves legacy WeaponSocketAuthoring transforms untouched for 1P arm-rig calibration compatibility.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWeaponSocketProfile : MonoBehaviour
    {
        public const string GripRName = "Grip_R";
        public const string GripLName = "Grip_L";
        public const string MuzzleName = "Muzzle";
        public const string FlashlightSocketName = "FlashlightSocket";

        [Header("Tactical Grip Classification")]
        [SerializeField] private WeaponGripStyle _gripStyle = WeaponGripStyle.LongGun;
        [SerializeField] private WeaponGripClass _gripClass = WeaponGripClass.LongGun;
        [SerializeField] private bool _usesLeftHandSupport = true;

        [Header("Canonical 4 Sockets (+Z Forward, +Y Up, Scale 1)")]
        [SerializeField] private Transform _gripR;
        [SerializeField] private Transform _gripL;
        [SerializeField] private Transform _muzzle;
        [SerializeField] private Transform _flashlightSocket;
        [SerializeField, HideInInspector] private bool _pistolPalmSeatCalibrated;

        public WeaponGripStyle GripStyle => _gripStyle;
        public WeaponGripClass GripClass => _gripClass;
        public bool UsesLeftHandSupport => _usesLeftHandSupport;
        public Transform Grip_R => _gripR;
        public Transform Grip_L => _gripL;
        public Transform GripR => _gripR;
        public Transform GripL => _gripL;
        public Transform Muzzle => _muzzle;
        public Transform FlashlightSocket => _flashlightSocket;
        public bool HasAllCanonicalSockets =>
            _gripR != null && _gripL != null && _muzzle != null && _flashlightSocket != null;

        public static CoopWeaponSocketProfile EnsureOnWeapon(
            GameObject weaponGo,
            string weaponIdHint = null,
            bool recalibrateGripL = false,
            CoopWeaponGripCatalog gripCatalog = null,
            bool isThirdPerson = false)
        {
            if (weaponGo == null)
                return null;

            if (!weaponGo.TryGetComponent<CoopWeaponSocketProfile>(out var profile))
                profile = weaponGo.AddComponent<CoopWeaponSocketProfile>();

            profile.EnsureCanonicalSockets(weaponIdHint, recalibrateGripL, gripCatalog, isThirdPerson);
            return profile;
        }

        public void ApplyGripCalibration(
            string weaponIdHint,
            CoopWeaponGripCatalog gripCatalog = null,
            bool isThirdPerson = false)
        {
            EnsureCanonicalSockets(
                weaponIdHint,
                recalibrateGripL: true,
                gripCatalog: gripCatalog,
                isThirdPerson: isThirdPerson);
        }

        public void EnsureCanonicalSockets(
            string weaponIdHint = null,
            bool recalibrateGripL = false,
            CoopWeaponGripCatalog gripCatalog = null,
            bool isThirdPerson = false)
        {
            TryGetComponent<WeaponSocketAuthoring>(out var legacySockets);

            string resolvedId = !string.IsNullOrEmpty(weaponIdHint)
                ? weaponIdHint
                : gameObject.name;

            WeaponGripProfileData calibration = gripCatalog != null
                ? gripCatalog.ResolveProfile(resolvedId)
                : WeaponGripCalibrationDomain.GetDefaultProfile(resolvedId);

            _gripClass = calibration.GripClass;
            _usesLeftHandSupport = calibration.UsesLeftHandSupport;

            if (!string.IsNullOrEmpty(weaponIdHint))
            {
                _gripStyle = TacticalRigKinematicsDomain.ResolveWeaponGripStyle(weaponIdHint);
            }
            else if (legacySockets != null)
            {
                _gripStyle = legacySockets.GripPoseType == WeaponGripPoseType.PistolTwoHanded
                    ? WeaponGripStyle.Pistol
                    : WeaponGripStyle.LongGun;
            }
            else
            {
                _gripStyle = TacticalRigKinematicsDomain.ResolveWeaponGripStyle(gameObject.name);
            }

            bool isPistol = _gripClass == WeaponGripClass.Pistol || _gripStyle == WeaponGripStyle.Pistol;
            bool isMelee = _gripClass == WeaponGripClass.Melee;

            if (_muzzle == null)
            {
                Transform existingMuzzle = transform.Find(MuzzleName);
                if (existingMuzzle != null)
                {
                    _muzzle = existingMuzzle;
                }
                else
                {
                    Transform legacyMuzzle = legacySockets != null && legacySockets.Muzzle != null
                        ? legacySockets.Muzzle
                        : transform.Find("MuzzleSocket");
                    Vector3 muzzlePos = legacyMuzzle != null
                        ? transform.InverseTransformPoint(legacyMuzzle.position)
                        : (isPistol ? new Vector3(0f, 0.055f, 0.16f) : new Vector3(0f, 0.045f, 0.44f));
                    _muzzle = FindOrCreateSocket(MuzzleName, muzzlePos);
                }
            }
            NormalizeCanonicalSocket(_muzzle, resetRotation: true);

            WeaponGripCalibrationDomain.ComputeClearedGripPositions(
                in calibration,
                _muzzle.localPosition.y,
                isThirdPerson,
                out Float3 clearedGripRDomain,
                out Float3 clearedGripLDomain);

            Vector3 calibratedGripR = new Vector3(clearedGripRDomain.X, clearedGripRDomain.Y, clearedGripRDomain.Z);
            Vector3 calibratedGripL = new Vector3(clearedGripLDomain.X, clearedGripLDomain.Y, clearedGripLDomain.Z);

            bool gripRCreated = _gripR == null;
            if (_gripR == null)
                _gripR = FindOrCreateSocket(GripRName, calibratedGripR);
            NormalizeCanonicalSocket(_gripR, resetRotation: true);

            bool gripLCreated = _gripL == null;
            if (_gripL == null)
                _gripL = FindOrCreateSocket(GripLName, calibratedGripL);
            NormalizeCanonicalSocket(_gripL, resetRotation: true);

            float rightClearance = calibration.MinSlideClearanceMeters > 0f
                ? calibration.MinSlideClearanceMeters
                : WeaponGripCalibrationDomain.DefaultMinSlideClearanceMeters;
            float leftClearance = isPistol
                ? rightClearance
                : WeaponGripCalibrationDomain.DefaultLongGunLeftHandClearanceMeters;

            bool violatesClearance = !isMelee && (
                !WeaponGripCalibrationDomain.IsHandBelowSlideClearance(_gripR.localPosition.y, _muzzle.localPosition.y, rightClearance)
                || !WeaponGripCalibrationDomain.IsHandBelowSlideClearance(_gripL.localPosition.y, _muzzle.localPosition.y, leftClearance));

            if (recalibrateGripL || !_pistolPalmSeatCalibrated || gripRCreated || gripLCreated || violatesClearance)
            {
                _gripR.localPosition = calibratedGripR;
                _gripL.localPosition = calibratedGripL;
                _pistolPalmSeatCalibrated = true;
            }

            if (_flashlightSocket == null)
            {
                Vector3 muzzleLocal = _muzzle != null ? _muzzle.localPosition : Vector3.zero;
                Vector3 railOffset = isPistol
                    ? new Vector3(0f, -0.028f, -0.035f)
                    : new Vector3(0.02f, -0.025f, -0.04f);
                _flashlightSocket = FindOrCreateSocket(FlashlightSocketName, muzzleLocal + railOffset);
            }
            NormalizeCanonicalSocket(_flashlightSocket, resetRotation: true);
        }

        private Transform FindOrCreateSocket(string socketName, Vector3 localPos)
        {
            Transform existing = transform.Find(socketName);
            if (existing != null)
                return existing;

            var go = new GameObject(socketName);
            go.layer = gameObject.layer;
            Transform tr = go.transform;
            tr.SetParent(transform, false);
            tr.localPosition = localPos;
            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one;
            return tr;
        }

        private void NormalizeCanonicalSocket(Transform socket, bool resetRotation)
        {
            if (socket == null)
                return;

            if (socket.parent != transform)
                socket.SetParent(transform, true);
            if (resetRotation)
                socket.localRotation = Quaternion.identity;
            socket.localScale = Vector3.one;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            DrawSocket(_gripR, Color.green, 0.015f, drawForward: false);
            DrawSocket(_gripL, Color.cyan, 0.015f, drawForward: false);
            DrawSocket(_muzzle, Color.red, 0.012f, drawForward: true);
            DrawSocket(_flashlightSocket, Color.yellow, 0.012f, drawForward: true);
        }

        private static void DrawSocket(Transform socket, Color color, float radius, bool drawForward)
        {
            if (socket == null)
                return;

            Vector3 pos = socket.position;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(pos, radius);
            if (drawForward)
                Gizmos.DrawLine(pos, pos + socket.forward * 0.12f);
        }
#endif
    }
}
