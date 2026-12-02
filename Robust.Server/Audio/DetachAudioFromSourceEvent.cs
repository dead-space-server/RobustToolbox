using Robust.Shared.Audio;
using Robust.Shared.GameObjects;

namespace Robust.Server.Audio;

// DS14
/// <summary>
/// Raised (broadcast) before a sound is attached to its source entity. Setting <see cref="Detach"/> plays it where the
/// source is instead, so it still reaches players the source itself is hidden from.
/// </summary>
[ByRefEvent]
public record struct DetachAudioFromSourceEvent(EntityUid Source, AudioParams Params)
{
    public bool Detach;
}
