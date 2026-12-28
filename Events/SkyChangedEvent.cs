using Luminology.Climate;

namespace Luminology.Events;

/// The sky changed. Weather emits it sticky with no place, so anything that listens later
/// still gets the current sky at once.
public readonly record struct SkyChangedEvent(Sky Sky);
