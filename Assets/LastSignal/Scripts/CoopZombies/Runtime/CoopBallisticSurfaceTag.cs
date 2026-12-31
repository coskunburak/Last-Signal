using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Optional ballistic surface override for props/windows/walls (Glass, Plaster, Metal, etc.).
    /// Falls back zero-alloc to CoopAudioSurfaceTag and TerrainCollider when absent.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBallisticSurfaceTag : MonoBehaviour
    {
        public BallisticSurfaceKind Surface = BallisticSurfaceKind.Glass;

        public static BallisticSurfaceKind Resolve(Collider col)
        {
            if (col == null)
                return BallisticSurfaceKind.Concrete;

            if (col.TryGetComponent<CoopBallisticSurfaceTag>(out CoopBallisticSurfaceTag direct))
                return direct.Surface;

            CoopBallisticSurfaceTag inherited = col.GetComponentInParent<CoopBallisticSurfaceTag>();
            if (inherited != null)
                return inherited.Surface;

            CoopSurfaceAudioTag audioTag = CoopAudioSurfaceTag.Resolve(col);
            if (audioTag != CoopSurfaceAudioTag.Default)
                return BallisticMaterialPhysicsDomain.FromAudioSurfaceTag(audioTag);

            if (col is TerrainCollider)
                return BallisticSurfaceKind.Dirt;

            return BallisticSurfaceKind.Concrete;
        }
    }
}
