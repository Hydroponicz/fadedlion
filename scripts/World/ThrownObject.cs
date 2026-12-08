using Godot;

namespace FadedLion;

/// <summary>A flare or alarm clock that's been thrown: lands, then lights up or rings, attracting attention.</summary>
public partial class ThrownObject : Node3D
{
    public bool IsFlare;
    public float Lifetime = 40f;
    private float _tick;
    private OmniLight3D _light;

    public static void Throw(Node parent, Vector3 from, Vector3 to, bool flare)
    {
        var obj = new ThrownObject { IsFlare = flare, Lifetime = flare ? 45f : 18f };
        parent.AddChild(obj);
        obj.GlobalPosition = from;
        var landing = new Vector3(to.X, 0.08f, to.Z);
        var t = obj.CreateTween();
        t.TweenProperty(obj, "global_position", landing, 0.45f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    public override void _Ready()
    {
        if (IsFlare)
        {
            AddToGroup(Groups.Flares);
            Build.Mesh(this, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 0.3f }, Vector3.Zero, Build.Glow(new Color(1f, 0.15f, 0.1f), 4f), false)
                .RotationDegrees = new Vector3(0, 0, 90);
            _light = new OmniLight3D { LightColor = new Color(1f, 0.2f, 0.12f), OmniRange = 9f, LightEnergy = 2.5f, Position = new Vector3(0, 0.4f, 0) };
            AddChild(_light);
        }
        else
        {
            AddToGroup(Groups.Alarms);
            Build.Mesh(this, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.07f }, new Vector3(0, 0.1f, 0), Build.Mat(new Color(0.8f, 0.2f, 0.2f), 0.4f, 0.5f))
                .RotationDegrees = new Vector3(90, 0, 0);
        }
    }

    public override void _Process(double delta)
    {
        Lifetime -= (float)delta;
        _tick -= (float)delta;
        if (_light != null)
            _light.LightEnergy = 2.2f + Mathf.Sin(Time.GetTicksMsec() * 0.03f) * 0.5f + (float)GD.RandRange(-0.3, 0.3);

        if (_tick <= 0)
        {
            _tick = IsFlare ? 3f : 1f;
            if (IsFlare)
                NoiseSystem.Emit(GetTree(), GlobalPosition, 6f, NoiseKind.Flare, this);
            else
            {
                NoiseSystem.Emit(GetTree(), GlobalPosition, 28f, NoiseKind.Alarm, this);
                Main.Instance?.Audio?.Play(Sfx.Alarm, GlobalPosition);
                Rotation = new Vector3(0, (float)GD.RandRange(-0.3, 0.3), 0);
            }
        }
        if (Lifetime <= 0) QueueFree();
    }
}
