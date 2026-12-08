using Godot;

namespace FadedLion;

/// <summary>
/// A hinged door. Lives on its own physics layer so the navmesh ignores it: aliens path "through" doors
/// and, when they find one closed, they have to deal with it somehow.
/// </summary>
public partial class Door : Node3D, IInteractable
{
    public const float Width = 1.6f;
    public bool IsOpen { get; private set; }
    public float Health { get; private set; } = 100f;
    public bool Broken { get; private set; }

    private StaticBody3D _panel;
    private float _closedYaw;
    private float _swing = 1f;

    public string Prompt => IsOpen ? "Close door" : "Open door";
    public Vector3 InteractPosition => _panel.GlobalPosition + Vector3.Up * 1.05f;
    public bool CanInteract => !Broken;

    public override void _Ready()
    {
        AddToGroup(Groups.Doors);
        AddToGroup(Groups.Interactable);
        _closedYaw = Rotation.Y;
        _panel = new StaticBody3D { CollisionLayer = Layers.Door, CollisionMask = 0 };
        AddChild(_panel);
        _panel.Position = new Vector3(Width / 2f, 0, 0);
        Build.SolidBox(_panel, new Vector3(Width, 2.1f, 0.08f), new Vector3(0, 1.05f, 0), Build.Mat(new Color(0.36f, 0.24f, 0.15f)));
        Build.Box(_panel, new Vector3(0.08f, 0.08f, 0.16f), new Vector3(Width * 0.4f, 1.0f, 0), Build.Mat(new Color(0.7f, 0.65f, 0.4f), 0.3f, 0.8f));
    }

    public void Interact(Player player) => SetOpen(!IsOpen, player.GlobalPosition, player);

    public void SetOpen(bool open, Vector3 fromPosition, Node opener = null)
    {
        if (Broken || open == IsOpen) return;
        IsOpen = open;
        if (open)
        {
            // Swing away from whoever opens it.
            var local = ToLocal(fromPosition);
            _swing = local.Z > 0 ? -1f : 1f;
        }
        var tween = CreateTween();
        tween.TweenProperty(this, "rotation:y", _closedYaw + (open ? _swing * Mathf.Pi / 2f : 0f), 0.25f);
        NoiseSystem.Emit(GetTree(), GlobalPosition, 6f, NoiseKind.Door, opener ?? this);
    }

    /// <summary>Called by aliens. Returns true if the door gave way.</summary>
    public bool Bash(float damage, Node basher)
    {
        if (Broken) return true;
        Health -= damage;
        NoiseSystem.Emit(GetTree(), GlobalPosition, 16f, NoiseKind.Impact, basher); // the basher doesn't "hear" itself
        Main.Instance?.Audio?.Play(Sfx.Bang, GlobalPosition);
        var t = CreateTween();
        t.TweenProperty(_panel, "position:z", 0.06f, 0.05f);
        t.TweenProperty(_panel, "position:z", 0f, 0.1f);
        if (Health > 0) return false;
        Broken = true;
        IsOpen = true;
        RemoveFromGroup(Groups.Interactable);
        _panel.QueueFree();
        return true;
    }
}
