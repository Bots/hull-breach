using UnityEngine;

namespace HullBreach.Audio
{
    /// <summary>
    /// MVP_PLAN Phase 8.3. Thin wrapper over AudioSource.PlayClipAtPoint
    /// for one-shot SFX -- deliberately not a pooled/managed audio
    /// system (that's real Phase 8 polish scope, not this pass).
    /// Anything that needs EVERY client to hear a sound (door open/
    /// close, puzzle solve/fail) should trigger this from a
    /// NetworkBehaviour's Render() watching Networked state, not from
    /// inside an RPC or an authority-gated method -- RPCs/OnSolve/
    /// OnFail only execute on the state-authority peer, so audio
    /// triggered there would only ever play for that one peer. Local-
    /// feedback-only sounds (interact clicks) are fine to call directly
    /// from wherever the interaction happens.
    /// </summary>
    public static class SfxPlayer
    {
        public static void PlayOneShot(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip == null)
            {
                return;
            }

            AudioSource.PlayClipAtPoint(clip, position, volume);
        }
    }
}
