using Robust.Shared.Audio;
using Robust.Shared.GameObjects;

namespace Robust.Server.Audio;

// DS14
/// <summary>
/// Raised (broadcast) before a sound is attached to its source entity. Setting <see cref="Detach"/> plays it where the
/// source is instead, so it still reaches players the source itself is hidden from. <see cref="Audio"/> is the sound's
/// own entity, already created, for content that wants to limit who receives it.
/// </summary>
[ByRefEvent]
public record struct DetachAudioFromSourceEvent(EntityUid Source, EntityUid Audio, AudioParams Params)
{
    public bool Detach;
}
