using Godot;

namespace FadedLion;

/// <summary>Footprint + roof of a building, so the roof can be hidden while the player is inside.</summary>
public sealed class House
{
    public Rect2 Footprint;
    public GeometryInstance3D Roof;
    public readonly System.Collections.Generic.List<Vector3> RoomCenters = new();

    public bool Contains(Vector3 p) => Footprint.HasPoint(new Vector2(p.X, p.Z));
}
