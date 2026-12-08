using Godot;

namespace FadedLion;

/// <summary>
/// A slow, glowing ball of plasma. Visible, lights up everything it passes, and can be dodged.
/// Bursts on impact; burns whatever it touches.
/// </summary>
public partial class PlasmaBolt : Node3D
{
    public Vector3 Velocity;
    public float Damage;
    public Color Color;
    public Alien Shooter;
    private float _life = 3.5f;
    private Rid _shooterRid;

    public static void Fire(Alien shooter, Vector3 from, Vector3 target, float speed, float damage, Color color)
    {
        var bolt = new PlasmaBolt
        {
            Velocity = (target - from).Normalized() * speed,
            Damage = damage,
            Color = color,
            Shooter = shooter,
        };
        Main.Instance.WorldRoot.AddChild(bolt);
        bolt.GlobalPosition = from;
    }

    public override void _Ready()
    {
        _shooterRid = IsInstanceValid(Shooter) ? Shooter.GetRid() : new Rid();
        Build.Mesh(this, new SphereMesh { Radius = 0.14f, Height = 0.28f }, Vector3.Zero, Build.Glow(Color, 8f), false);
        Build.Mesh(this, new SphereMesh { Radius = 0.3f, Height = 0.6f }, Vector3.Zero, Build.Transparent(new Color(Color, 0.25f), true), false);
        AddChild(new OmniLight3D { LightColor = Color, OmniRange = 7f, LightEnergy = 2.5f });
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _life -= dt;
        var from = GlobalPosition;
        var to = from + Velocity * dt;
        var query = PhysicsRayQueryParameters3D.Create(from, to, Layers.Sight | Layers.Player);
        if (_shooterRid.IsValid) query.Exclude = new Godot.Collections.Array<Rid> { _shooterRid };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0)
        {
            var point = (Vector3)hit["position"];
            var collider = hit["collider"].AsGodotObject();
            if (collider is Player p) p.TakeDamage(Damage, Shooter, bleedChance: 0.05f, burn: true);
            Burst(point, collider is Player);
            return;
        }
        GlobalPosition = to;
        Scale = Vector3.One * (1f + Mathf.Sin(Time.GetTicksMsec() * 0.05f) * 0.15f);
        if (_life <= 0) QueueFree();
    }

    private void Burst(Vector3 at, bool hitPlayer)
    {
        var player = Main.Instance.Player;
        if (!hitPlayer && player.GlobalPosition.DistanceTo(at) < 2.2f)
            player.TakeDamage(Damage * 0.4f, Shooter, bleedChance: 0f, burn: true);
        NoiseSystem.Emit(GetTree(), at, 10f, NoiseKind.Impact, Shooter);
        Main.Instance.Audio.Play(Sfx.Bang, at);
        var flash = new OmniLight3D { LightColor = Color, OmniRange = 6f, LightEnergy = 6f };
        Main.Instance.WorldRoot.AddChild(flash);
        flash.GlobalPosition = at;
        var t = flash.CreateTween();
        t.TweenProperty(flash, "light_energy", 0f, 0.5f);
        t.TweenCallback(Callable.From(flash.QueueFree));
        QueueFree();
    }
}
