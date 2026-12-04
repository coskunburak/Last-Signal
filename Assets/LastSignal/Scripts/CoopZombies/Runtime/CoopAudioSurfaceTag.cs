using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Floor/prop collider surface tag resolved zero-alloc by CoopFootstepAudioPresenter.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopAudioSurfaceTag : MonoBehaviour
    {
        public CoopSurfaceAudioTag Surface = CoopSurfaceAudioTag.Concrete;

        public static CoopSurfaceAudioTag Resolve(Collider col)
        {
            if (col == null)
                return CoopSurfaceAudioTag.Default;

            CoopAudioSurfaceTag tag = col.GetComponentInParent<CoopAudioSurfaceTag>();
            return tag != null ? tag.Surface : CoopSurfaceAudioTag.Default;
        }
    }
}
