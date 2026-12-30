namespace Luminology.Game.Events;

/// A power grid is ready to hear from producers and consumers. The grid emits it sticky with
/// no place, so a producer or consumer answers it whether it joined before or after the grid.
public readonly record struct PowerGridReadyEvent;
