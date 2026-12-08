using Godot;

namespace FadedLion;

/// <summary>Angled, isometric-style follow camera. Middle-mouse drag or , . to rotate, wheel to zoom.</summary>
public partial class CameraRig : Node3D
{
    public Node3D Target;
    public Camera3D Camera { get; private set; }
    public float Yaw { get; private set; } = Mathf.Pi / 4f;

    private float _zoom = 17f;
    private const float Pitch = -52f;
    private float _shake;
    private bool _dragging;

    public override void _Ready()
    {
        Camera = new Camera3D { Fov = 42f, Current = true, Far = 200f };
        AddChild(Camera);
        Camera.RotationDegrees = new Vector3(Pitch, 0, 0);
    }

    public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("zoom_in")) _zoom = Mathf.Max(8f, _zoom - 1.2f);
        if (e.IsActionPressed("zoom_out")) _zoom = Mathf.Min(30f, _zoom + 1.2f);
        if (e.IsActionPressed("cam_drag")) _dragging = true;
        if (e.IsActionReleased("cam_drag")) _dragging = false;
        if (_dragging && e is InputEventMouseMotion motion)
            Yaw -= motion.Relative.X * 0.006f;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Input.IsActionPressed("cam_left")) Yaw += 1.8f * dt;
        if (Input.IsActionPressed("cam_right")) Yaw -= 1.8f * dt;

        if (Target != null && IsInstanceValid(Target))
            GlobalPosition = GlobalPosition.Lerp(Target.GlobalPosition, 1f - Mathf.Exp(-8f * dt));
        Rotation = new Vector3(0, Yaw, 0);

        float pitchRad = Mathf.DegToRad(-Pitch);
        var offset = new Vector3(0, Mathf.Sin(pitchRad), Mathf.Cos(pitchRad)) * _zoom;
        var shake = Vector3.Zero;
        if (_shake > 0)
        {
            _shake = Mathf.Max(0, _shake - dt * 2.5f);
            shake = new Vector3((float)GD.RandRange(-1, 1), (float)GD.RandRange(-1, 1), 0) * _shake * 0.25f;
        }
        Camera.Position = offset + shake;
    }

    /// <summary>Camera-relative ground directions for movement.</summary>
    public Vector3 Forward => new Vector3(-Mathf.Sin(Yaw), 0, -Mathf.Cos(Yaw));
    public Vector3 Right => new Vector3(Mathf.Cos(Yaw), 0, -Mathf.Sin(Yaw));
}
