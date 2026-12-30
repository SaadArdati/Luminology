namespace Luminology.Game.Climate;

// What the sky is doing right now. The weather system derives it, and things react to it.
public readonly record struct Sky(bool IsDaytime, bool IsRaining)
{
    public bool HasSunlight => IsDaytime && !IsRaining;
}
