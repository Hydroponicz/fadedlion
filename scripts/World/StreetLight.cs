using Godot;

namespace FadedLion;

/// <summary>A street lamp. Some still work at night. Some alien technology doesn't agree with them.</summary>
public partial class StreetLight : Node3D
{
    public bool Working = true;
    private OmniLight3D _light;
    private MeshInstance3D _bulb;
    private float _disturb;

    public override void _Ready()
    {
        AddToGroup(Groups.StreetLights);
        var body = new StaticBody3D { CollisionLayer = Layers.World };
        AddChild(body);
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.1f, Height = 4.5f }, Position = new Vector3(0, 2.25f, 0) });
        var metal = Build.Mat(new Color(0.2f, 0.22f, 0.24f), 0.5f, 0.6f);
        Build.Mesh(this, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.09f, Height = 4.5f }, new Vector3(0, 2.25f, 0), metal);
        Build.Box(this, new Vector3(0.9f, 0.08f, 0.12f), new Vector3(0.4f, 4.45f, 0), metal);
        _bulb = Build.Mesh(this, new SphereMesh { Radius = 0.14f, Height = 0.2f }, new Vector3(0.8f, 4.35f, 0), Build.Glow(new Color(1f, 0.85f, 0.6f), 3f), false);
        _light = new OmniLight3D { Position = new Vector3(0.8f, 4.1f, 0), OmniRange = 11f, LightEnergy = 1.6f, LightColor = new Color(1f, 0.82f, 0.55f), ShadowEnabled = false };
        AddChild(_light);
    }

    /// <summary>Electromagnetic interference makes the lamp stutter for a while.</summary>
    public void Disturb(float seconds) => _disturb = Mathf.Max(_disturb, seconds);

    public override void _Process(double delta)
    {
        var clock = Main.Instance?.Clock;
        if (clock == null) return;
        bool on = Working && clock.Daylight < 0.4f;
        if (_disturb > 0)
        {
            _disturb -= (float)delta;
            on = on && GD.Randf() > 0.55f;
        }
        _light.Visible = on;
        _bulb.Visible = on;
    }
}
