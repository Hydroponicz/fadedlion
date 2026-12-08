using Godot;

namespace FadedLion;

public enum NoiseKind { Footstep, SneakStep, Combat, Door, Search, Shriek, Alarm, Flare, Impact, Voice }

/// <summary>
/// Sound propagation. Everything the player does makes noise; aliens may (or may not) hear it,
/// depending on what kind of creature they turned out to be.
/// </summary>
public static class NoiseSystem
{
    public static void Emit(SceneTree tree, Vector3 position, float radius, NoiseKind kind, Node source = null)
    {
        if (tree == null) return;
        foreach (var node in tree.GetNodesInGroup(Groups.Aliens))
        {
            if (node is Alien alien && alien != source && GodotObject.IsInstanceValid(alien))
                alien.HearNoise(position, radius, kind);
        }
        if (kind != NoiseKind.Footstep && kind != NoiseKind.SneakStep)
            Main.Instance?.Player?.ShowNoiseRing(position, radius, source is Player);
    }
}

public static class Groups
{
    public const string Aliens = "aliens";
    public const string Interactable = "interactable";
    public const string Doors = "doors";
    public const string Flares = "flares";
    public const string Alarms = "alarms";
    public const string StreetLights = "street_lights";
}
