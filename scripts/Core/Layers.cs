namespace FadedLion;

/// <summary>Physics layer bit masks used across the game.</summary>
public static class Layers
{
    public const uint World = 1;      // layer 1: static geometry (walls, furniture, ground)
    public const uint Player = 2;     // layer 2
    public const uint Alien = 4;      // layer 3
    public const uint Door = 16;      // layer 5: doors (excluded from navmesh baking so aliens path through them)

    /// <summary>What blocks line of sight.</summary>
    public const uint Sight = World | Door;
}
