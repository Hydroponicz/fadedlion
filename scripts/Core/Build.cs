using Godot;

namespace FadedLion;

/// <summary>Small helpers for building primitive geometry from code (the game ships with no art assets).</summary>
public static class Build
{
    public static StandardMaterial3D Mat(Color color, float roughness = 0.9f, float metallic = 0f)
        => new() { AlbedoColor = color, Roughness = roughness, Metallic = metallic };

    public static StandardMaterial3D Glow(Color color, float energy = 2f)
        => new() { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = energy };

    public static StandardMaterial3D Transparent(Color color, bool unshaded = false)
        => new()
        {
            AlbedoColor = color,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };

    public static MeshInstance3D Mesh(Node parent, Mesh mesh, Vector3 position, Material mat, bool shadows = true)
    {
        var mi = new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = mat };
        if (!shadows) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(mi);
        return mi;
    }

    public static MeshInstance3D Box(Node parent, Vector3 size, Vector3 position, Material mat, bool shadows = true)
        => Mesh(parent, new BoxMesh { Size = size }, position, mat, shadows);

    /// <summary>Adds a visible box plus a matching collision shape to a body.</summary>
    public static void SolidBox(CollisionObject3D body, Vector3 size, Vector3 position, Material mat)
    {
        Box(body, size, position, mat);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = position });
    }

    public static StaticBody3D StaticBox(Node parent, Vector3 size, Vector3 position, Material mat, uint layer = Layers.World)
    {
        var body = new StaticBody3D { CollisionLayer = layer, CollisionMask = 0 };
        parent.AddChild(body);
        body.Position = position;
        SolidBox(body, size, Vector3.Zero, mat);
        return body;
    }

    /// <summary>8-way compass direction from one point to another (map north = -Z).</summary>
    public static string Compass(Vector3 from, Vector3 to)
    {
        var d = to - from;
        float angle = Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z));
        if (angle < 0) angle += 360;
        string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        return names[(int)Mathf.Round(angle / 45f) % 8];
    }

    public static Vector3 Flat(this Vector3 v) => new(v.X, 0, v.Z);

    /// <summary>True if nothing in the sight mask lies between the two points.</summary>
    public static bool LineOfSight(Node3D context, Vector3 from, Vector3 to, Godot.Collections.Array<Rid> exclude = null)
    {
        var space = context.GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(from, to, Layers.Sight, exclude);
        return space.IntersectRay(query).Count == 0;
    }
}
