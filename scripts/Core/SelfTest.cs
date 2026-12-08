using System.Linq;
using Godot;

namespace FadedLion;

/// <summary>
/// Developer smoke test: run with `godot --path . -- --selftest` (add --headless to skip rendering).
/// Spawns an alien near the player and prints how the simulation behaves, then quits.
/// </summary>
public partial class SelfTest : Node
{
    private float _t;
    private float _print;
    private Alien _alien;
    private Vector3? _inspect;
    private bool _shot;

    public override void _Ready()
    {
        var main = Main.Instance;
        var map = main.WorldRoot.GetWorld3D().NavigationMap;
        GD.Print($"[selftest] species: {main.Species.Designation} {main.Species.Plan} traits: {string.Join(", ", main.Species.Traits)}");
        GD.Print($"[selftest] navmesh polygons: {NavigationServer3D.MapGetIterationId(map)} iteration, player at {main.Player.GlobalPosition}");
        var testPath = NavigationServer3D.MapGetPath(map, main.Player.GlobalPosition, main.Player.GlobalPosition + new Vector3(25, 0, 25), true);
        GD.Print($"[selftest] test path points: {testPath.Length}");
        var inside = NavigationServer3D.MapGetClosestPoint(map, main.Player.GlobalPosition);
        GD.Print($"[selftest] closest navmesh point to player: {inside} (off by {inside.DistanceTo(main.Player.GlobalPosition):0.00})");
        var road = NavigationServer3D.MapGetClosestPoint(map, new Vector3(-22, 0, -22));
        var p2 = NavigationServer3D.MapGetPath(map, road, main.Player.GlobalPosition, true);
        GD.Print($"[selftest] road->player path: {p2.Length} pts, ends {(p2.Length > 0 ? p2[^1].DistanceTo(main.Player.GlobalPosition) : -1):0.00}m from player");
        int ok = 0, total = 0;
        foreach (var house in main.Houses)
        foreach (var room in house.RoomCenters)
        {
            total++;
            var path = NavigationServer3D.MapGetPath(map, road, room, true);
            if (path.Length > 0 && path[^1].Flat().DistanceTo(room.Flat()) < 1.2f) ok++;
            else
            {
                var door = GetTree().GetNodesInGroup(Groups.Doors).OfType<Door>().OrderBy(d => d.GlobalPosition.DistanceTo(room)).First();
                var hinge = door.GlobalPosition;
                var along = door.GlobalTransform.Basis.X.Normalized();
                var normal = door.GlobalTransform.Basis.Z.Normalized();
                var mid = hinge + along * Door.Width / 2f;
                string probe = "";
                foreach (float o in new[] { -1.5f, -0.75f, 0f, 0.75f, 1.5f })
                {
                    var q = mid + normal * o;
                    var c = NavigationServer3D.MapGetClosestPoint(map, q);
                    probe += $" {o:+0.0;-0.0}:{c.Flat().DistanceTo(q.Flat()):0.00}";
                }
                _inspect ??= mid;
                GD.Print($"[selftest]   unreachable room at {room}; door open={door.IsOpen} rotY={Mathf.RadToDeg(door.Rotation.Y):0} navgap{probe}; path end {(path.Length > 0 ? path[^1] : Vector3.Zero)}");
            }
        }
        GD.Print($"[selftest] reachable rooms: {ok}/{total}");
        var args = OS.GetCmdlineUserArgs();
        int hourIdx = System.Array.IndexOf(args, "--hour");
        if (hourIdx >= 0) main.Clock.SetHour(float.Parse(args[hourIdx + 1], System.Globalization.CultureInfo.InvariantCulture));
        if (args.Contains("--outside"))
        {
            main.Player.GlobalPosition = NavigationServer3D.MapGetClosestPoint(map, new Vector3(-22, 0, 4));
        }
        var offset = args.Contains("--near") ? main.Player.Facing * 4f : new Vector3(14, 0, 0);
        var spot = NavigationServer3D.MapGetClosestPoint(map, main.Player.GlobalPosition + offset);
        _alien = main.Director.SpawnAlien(spot);
        GD.Print($"[selftest] spawned alien at {spot}");
        if (args.Contains("--light")) main.Player.ToggleFlashlight();
        if (args.Contains("--items")) CallDeferred(MethodName.ItemTest);
        if (args.Contains("--guns")) GunTest();
        // Make noise so it comes looking.
        if (!args.Contains("--quiet")) NoiseSystem.Emit(GetTree(), main.Player.GlobalPosition, 40f, NoiseKind.Combat, main.Player);
    }

    private async void GunTest()
    {
        var main = Main.Instance;
        var p = main.Player;
        var tree = GetTree();
        var rifle = ItemDb.Create("rifle");
        rifle.Loaded = 2;
        p.Inventory.Add(rifle);
        p.Inventory.Add(ItemDb.Create("ammo_308"));
        p.UseItem(rifle);
        GD.Print($"[guns] equipped={p.Equipped?.Def.Name} loaded={rifle.Loaded} reserve={p.Inventory.Rounds("ammo_308")}");
        float hp0 = _alien.Health;
        int shots = 0;
        while (_alien.Alive && shots < 6)
        {
            p.AimAt(_alien.GlobalPosition + Vector3.Up * _alien.Species.Height * 0.5f);
            await ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
            int before = rifle.Loaded;
            p.FireGun();
            if (rifle.Loaded < before) shots++;
            GD.Print($"[guns] shot {shots}: loaded={rifle.Loaded} alien hp={_alien.Health:0} state={_alien.State} reloading={p.Reloading}");
            for (int i = 0; i < 90; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (rifle.Loaded == 0 && !p.Reloading) p.StartReload();
            while (p.Reloading) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        GD.Print($"[guns] alien hp {hp0:0} -> {_alien.Health:0}, alive={_alien.Alive}, loaded={rifle.Loaded}, reserve={p.Inventory.Rounds("ammo_308")}");
    }

    private void ItemTest()
    {
        var main = Main.Instance;
        var p = main.Player;
        // Loot every container in the player's house.
        int searched = 0;
        foreach (var c in GetTree().GetNodesInGroup(Groups.Interactable).OfType<LootContainer>()
                     .Where(c => c.GlobalPosition.DistanceTo(p.GlobalPosition) < 9f).ToList())
        {
            c.Interact(p);
            searched++;
        }
        GD.Print($"[items] searched {searched} containers, carrying: {string.Join(", ", p.Inventory.Items.Select(i => i.Def.Name))}");
        foreach (var id in new[] { "bat", "beans", "water", "bandage", "battery", "flare", "alarm", "shard", "cell", "pills" })
            p.Inventory.Add(ItemDb.Create(id));
        p.Stats.Bleeding = true;
        p.Stats.Hunger = 60;
        foreach (var item in p.Inventory.Items.ToList()) p.UseItem(item);
        GD.Print($"[items] after using all: hunger={p.Stats.Hunger:0} thirst={p.Stats.Thirst:0} bleeding={p.Stats.Bleeding} battery={p.Battery:0} equipped={p.Equipped?.Def.Name} known={main.Journal.KnownCount} flares={GetTree().GetNodesInGroup(Groups.Flares).Count} alarms={GetTree().GetNodesInGroup(Groups.Alarms).Count}");
        // Melee the test alien until it dies.
        if (IsInstanceValid(_alien))
        {
            int swings = 0;
            while (_alien.Alive && swings < 60)
            {
                _alien.TakeDamage(p.Equipped?.Def.Damage ?? 7f, p.GlobalPosition, 1f, melee: true);
                swings++;
            }
            GD.Print($"[items] alien alive={_alien.Alive} after {swings} hits; kills={main.Journal.Kills}; remains={GetTree().GetNodesInGroup(Groups.Interactable).OfType<LootContainer>().Count(c => c.DisplayName == "Alien Remains")}");
        }
        p.DropItem(p.Equipped);
        GD.Print($"[items] dropped weapon, equipped={p.Equipped?.Def.Name ?? "none"}");
        GD.Print(main.Journal.BuildText().Split('\n').Length > 5 ? "[items] journal text ok" : "[items] journal text short");
    }

    private void Capture()
    {
        RenderingServer.FramePostDraw -= Capture;
        var args = OS.GetCmdlineUserArgs();
        var path = args[System.Array.IndexOf(args, "--shot") + 1];
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"[selftest] screenshot saved to {path}");
        GetTree().Quit();
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        _print -= (float)delta;
        var main = Main.Instance;
        if (_print <= 0)
        {
            _print = 1f;
            string a = IsInstanceValid(_alien) ? $"{_alien.State} dist={_alien.GlobalPosition.DistanceTo(main.Player.GlobalPosition):0.0} hp={_alien.Health:0} {(OS.GetCmdlineUserArgs().Contains("--verbose") ? _alien.DebugInfo : "")}" : "gone";
            var s = main.Player.Stats;
            GD.Print($"[selftest] t={_t:0} {main.Clock.TimeString} alien: {a} | player hp={s.Health:0} panic={s.Panic:0} aliens={main.Director.AliveCount} known={main.Journal.KnownCount}");
        }
        var args = OS.GetCmdlineUserArgs();
        int shotIdx = System.Array.IndexOf(args, "--shot");
        if (shotIdx >= 0 && !_shot && _t > 2.5f)
        {
            _shot = true;
            if (args.Contains("--inspect") && _inspect is Vector3 at)
            {
                var cam = new Camera3D { Current = true, Projection = Camera3D.ProjectionType.Orthogonal, Size = 14f };
                main.AddChild(cam);
                cam.GlobalPosition = at + Vector3.Up * 20f;
                cam.RotationDegrees = new Vector3(-90, 0, 0);
                foreach (var h in main.Houses) h.Roof.Visible = false;
            }
            RenderingServer.FramePostDraw += Capture;
        }
        if (_t > 25f || main.IsGameOver)
        {
            GD.Print($"[selftest] done. gameover={main.IsGameOver}");
            GetTree().Quit();
        }
    }
}
