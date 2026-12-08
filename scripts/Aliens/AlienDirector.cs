using System.Linq;
using Godot;

namespace FadedLion;

/// <summary>
/// Paces the horror: initial visitors at the impact site, new landings over time (more at night),
/// and sounds in the dark that tell you something is near without telling you what.
/// </summary>
public partial class AlienDirector : Node
{
    public AlienSpecies Species { get; private set; }
    public Vector3 AbductionPoint { get; private set; }
    public int Landings { get; private set; }

    private RandomNumberGenerator _rng;
    private bool _started;
    private float _landingTimer;
    private float _whisperTimer = 25f;

    public void Setup(AlienSpecies species, RandomNumberGenerator rng)
    {
        Species = species;
        _rng = rng;
    }

    public void Begin(Vector3 impactSite)
    {
        AbductionPoint = impactSite;
        _started = true;
        int initial = _rng.RandiRange(2, 3);
        for (int i = 0; i < initial; i++)
        {
            float a = _rng.RandfRange(0, Mathf.Tau);
            var p = impactSite + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * _rng.RandfRange(6f, 12f);
            SpawnAlien(Snap(p), false, impactSite);
        }
        _landingTimer = _rng.RandfRange(150f, 240f); // game minutes until the next landing
    }

    public int AliveCount => GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>().Count(a => a.Alive && !a.IsDecoy);

    public override void _Process(double delta)
    {
        if (!_started || Main.Instance.IsGameOver) return;
        var clock = Main.Instance.Clock;
        var player = Main.Instance.Player;

        _landingTimer -= clock.LastDeltaMinutes * (clock.IsNight ? 2f : 1f);
        int max = Mathf.Min(3 + clock.Day * 2, 14);
        if (_landingTimer <= 0)
        {
            _landingTimer = _rng.RandfRange(120f, 260f) / Mathf.Min(1f + (clock.Day - 1) * 0.25f, 2f);
            if (AliveCount < max) Landing(player.GlobalPosition);
        }

        // Sounds in the dark.
        _whisperTimer -= (float)delta;
        if (_whisperTimer <= 0 && !player.Sleeping)
        {
            _whisperTimer = _rng.RandfRange(14f, 32f);
            var near = GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>()
                .Where(a => a.Alive && !a.Perceived && a.State is not (AlienState.Dormant or AlienState.Disguised))
                .OrderBy(a => a.GlobalPosition.DistanceTo(player.GlobalPosition))
                .FirstOrDefault();
            if (near != null && near.GlobalPosition.DistanceTo(player.GlobalPosition) < 24f)
            {
                string dir = Build.Compass(player.GlobalPosition, near.GlobalPosition);
                string what = Main.Instance.Journal.SeenAppearance || _rng.Randf() < 0.5f ? Species.Sound : "something you can't place";
                Main.Instance.Hud.Log($"You hear {what} to the {dir}.", new Color(0.85f, 0.75f, 1f));
                player.Stats.AddPanic(5f);
            }
        }
    }

    private void Landing(Vector3 near)
    {
        Landings++;
        float a = _rng.RandfRange(0, Mathf.Tau);
        var p = near + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * _rng.RandfRange(32f, 58f);
        p.X = Mathf.Clamp(p.X, -TownGenerator.HalfSize + 6, TownGenerator.HalfSize - 6);
        p.Z = Mathf.Clamp(p.Z, -TownGenerator.HalfSize + 6, TownGenerator.HalfSize - 6);
        p = Snap(p);

        // A column of light from the sky.
        var root = Main.Instance.WorldRoot;
        var beam = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 2.5f, BottomRadius = 1.2f, Height = 80f },
            MaterialOverride = Build.Transparent(new Color(Species.EyeColor, 0.18f), true),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(beam);
        beam.GlobalPosition = p + Vector3.Up * 40f;
        var light = new OmniLight3D { LightColor = Species.EyeColor, OmniRange = 16f, LightEnergy = 4f, Position = new Vector3(0, -38f, 0) };
        beam.AddChild(light);
        var t = beam.CreateTween();
        t.TweenInterval(3f);
        t.TweenCallback(Callable.From(() =>
        {
            int count = _rng.RandiRange(1, 1 + Mathf.Min(Main.Instance.Clock.Day, 3));
            for (int i = 0; i < count; i++)
                SpawnAlien(Snap(p + new Vector3(_rng.RandfRange(-2.5f, 2.5f), 0, _rng.RandfRange(-2.5f, 2.5f))), false, p);
        }));
        t.TweenProperty(light, "light_energy", 0f, 6f);
        t.Parallel().TweenProperty(beam, "scale", new Vector3(0.05f, 1f, 0.05f), 6f);
        t.TweenCallback(Callable.From(beam.QueueFree));

        var player = Main.Instance.Player;
        Main.Instance.Audio.Play(Sfx.Hum);
        NoiseSystem.Emit(GetTree(), p, 10f, NoiseKind.Impact, this);
        if (!player.Sleeping)
            Main.Instance.Hud.Log($"A column of light touches down to the {Build.Compass(player.GlobalPosition, p)}.", new Color(0.7f, 1f, 0.85f));
        player.Stats.AddPanic(12f);
    }

    public Alien SpawnAlien(Vector3 position, bool decoy = false, Vector3? home = null)
    {
        var alien = new Alien { Species = Species, IsDecoy = decoy, Home = home ?? position };
        Main.Instance.WorldRoot.AddChild(alien);
        alien.GlobalPosition = position + Vector3.Up * 0.1f;
        alien.Rotation = new Vector3(0, _rng.RandfRange(0, Mathf.Tau), 0);
        return alien;
    }

    private Vector3 Snap(Vector3 p)
    {
        var map = Main.Instance.WorldRoot.GetWorld3D().NavigationMap;
        var snapped = NavigationServer3D.MapGetClosestPoint(map, p);
        return snapped == Vector3.Zero && p.Length() > 1f ? p : snapped;
    }
}
