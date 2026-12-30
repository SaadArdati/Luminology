using Luminology.Game.Climate;

namespace Luminology.Game.Events;

/// The sky changed. Weather emits it sticky with no place, so anything that listens later
/// still gets the current sky at once.
public readonly record struct SkyChangedEvent(Sky Sky);
