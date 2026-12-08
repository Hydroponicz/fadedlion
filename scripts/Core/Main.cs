using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FadedLion;

/// <summary>
/// Entry point. Builds the whole game from code: environment, town, navigation, player, aliens, UI and sound.
/// </summary>
public partial class Main : Node3D
{
    public static Main Instance { get; private set; }

    public Node3D WorldRoot { get; private set; }
    public GameClock Clock { get; private set; }
    public Player Player { get; private set; }
    public CameraRig CameraRig { get; private set; }
    public Hud Hud { get; private set; }
    public FieldJournal Journal { get; private set; }
    public ProceduralAudio Audio { get; private set; }
    public AlienDirector Director { get; private set; }
    public AlienSpecies Species { get; private set; }
    public bool IsGameOver { get; private set; }

    private readonly List<House> _houses = new();
    private NavigationRegion3D _navRegion;
    private TownGenerator _town;
    public IReadOnlyList<House> Houses => _houses;
    private RandomNumberGenerator _rng;

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always; // so pause / restart keep working
        InputSetup.Register();
        _rng = new RandomNumberGenerator();
        _rng.Randomize();
        var args = OS.GetCmdlineUserArgs();
        int seedIdx = System.Array.IndexOf(args, "--seed");
        if (seedIdx >= 0 && seedIdx + 1 < args.Length && ulong.TryParse(args[seedIdx + 1], out var seed)) _rng.Seed = seed;
        GD.Print($"Faded Lion - world seed {_rng.Seed}");

        WorldRoot = new Node3D { Name = "World", ProcessMode = ProcessModeEnum.Pausable };
        AddChild(WorldRoot);

        // --- Environment & lighting
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            SsaoEnabled = true,
            GlowEnabled = true,
        };
        AddChild(new WorldEnvironment { Environment = env });
        var sun = new DirectionalLight3D { ShadowEnabled = true };
        sun.DirectionalShadowMaxDistance = 60f;
        AddChild(sun);
        var moon = new DirectionalLight3D { LightColor = new Color(0.55f, 0.65f, 1f), RotationDegrees = new Vector3(-60, 30, 0) };
        AddChild(moon);

        Clock = new GameClock { ProcessMode = ProcessModeEnum.Pausable };
        AddChild(Clock);
        Clock.Setup(sun, moon, env);

        // --- Town + navigation
        _navRegion = new NavigationRegion3D
        {
            NavigationMesh = new NavigationMesh
            {
                AgentRadius = 0.5f,
                AgentHeight = 1.5f,
                AgentMaxClimb = 0.25f,
                CellSize = 0.25f,
                CellHeight = 0.25f,
                GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
                GeometryCollisionMask = Layers.World,
            },
        };
        WorldRoot.AddChild(_navRegion);
        _town = new TownGenerator(_navRegion, _rng);
        _town.Generate();
        _houses.AddRange(_town.Houses);

        // --- The visitors (rolled fresh every run)
        Species = AlienSpecies.Generate(_rng);
        Journal = new FieldJournal(Species, _rng);

        // --- Player & camera
        Player = new Player { Name = "Player" };
        CameraRig = new CameraRig();
        WorldRoot.AddChild(CameraRig);
        Player.Setup(CameraRig);
        WorldRoot.AddChild(Player);
        Player.GlobalPosition = _town.PlayerSpawn;
        CameraRig.Target = Player;
        CameraRig.GlobalPosition = Player.GlobalPosition;

        // --- UI, sound, director
        Audio = new ProceduralAudio { ProcessMode = ProcessModeEnum.Always };
        AddChild(Audio);
        Hud = new Hud();
        AddChild(Hud);
        Hud.Setup(Player, Clock, Journal);
        Director = new AlienDirector { ProcessMode = ProcessModeEnum.Pausable };
        AddChild(Director);
        Director.Setup(Species, _rng);

        _navRegion.BakeFinished += OnNavigationReady;
        _navRegion.BakeNavigationMesh(true);

        Hud.Log("You wake on the floor of a house that isn't yours. The power is out.", new Color(0.85f, 0.85f, 0.75f));
        Hud.Log("Three nights ago something fell from the sky. Then the screaming started. Then the silence.", new Color(0.85f, 0.85f, 0.75f));
        Hud.Log("Search the house (E). Find food, water, something to fight with.", new Color(0.75f, 0.85f, 1f));
    }

    private async void OnNavigationReady()
    {
        // The navigation map syncs on a later physics frame; wait until it answers queries.
        var map = WorldRoot.GetWorld3D().NavigationMap;
        for (int i = 0; i < 60 && NavigationServer3D.MapGetIterationId(map) < 2 + 1; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        for (int i = 0; i < 60 && NavigationServer3D.MapGetClosestPoint(map, Player.GlobalPosition) == Vector3.Zero; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (!IsInstanceValid(this)) return;
        Director.Begin(_town.ImpactSite);
        if (OS.GetCmdlineUserArgs().Contains("--selftest")) AddChild(new SelfTest());
        Hud.Log($"There's a faint green glow on the horizon to the {Build.Compass(Player.GlobalPosition, _town.ImpactSite)}.", new Color(0.7f, 1f, 0.85f));
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed("pause") && !IsGameOver)
            GetTree().Paused = !GetTree().Paused;
        if (IsGameOver && Input.IsActionJustPressed("restart"))
        {
            GetTree().Paused = false;
            GetTree().ReloadCurrentScene();
            return;
        }
        if (Player == null) return;

        // Hide the roof of whichever building the player is in (it keeps casting shadow, so interiors stay dim).
        foreach (var house in _houses)
        {
            bool inside = house.Contains(Player.GlobalPosition);
            house.Roof.CastShadow = inside ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.On;
        }

        // Feed the soundscape.
        float nearest = Player.NearestAlienDistance();
        Audio.Tension = Mathf.Clamp(1f - nearest / 30f, 0f, 1f) * 0.8f + (Clock.IsNight ? 0.2f : 0f);
        Audio.Panic = Player.Stats.PanicNormalized;
    }

    public void GameOver(string reason)
    {
        if (IsGameOver) return;
        IsGameOver = true;
        Clock.SpeedMultiplier = 1f;
        float hours = (Clock.TotalMinutes - (7 * 60 + 30)) / 60f;
        string summary = $"You survived {hours:0.0} hours (day {Clock.Day}).\n" +
                         $"Killed: {Journal.Kills}    Behaviours learned: {Journal.KnownCount} of {Journal.TotalTraits}\n\n" +
                         $"What they were: {Species.Description}";
        Hud.ShowGameOver(reason, summary);
    }
}
