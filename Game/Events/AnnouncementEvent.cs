namespace Luminology.Game.Events;

/// News for the player. Anything can emit it with no place, and Root prints it.
public readonly record struct AnnouncementEvent(string Text);
