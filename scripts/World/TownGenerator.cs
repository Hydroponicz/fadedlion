using System.Collections.Generic;
using Godot;

namespace FadedLion;

/// <summary>
/// Procedurally lays out a small grid town: roads, houses with rooms and lootable furniture,
/// sheds, wrecked cars, trees, street lamps, and the impact site where they arrived.
/// All collision geometry is parented under the navigation region so it can be baked.
/// </summary>
public sealed class TownGenerator
{
    public const float HalfSize = 80f;
    private const float WallHeight = 2.6f;
    private const float WallThick = 0.2f;
    private static readonly float[] RoadLines = { -66f, -22f, 22f, 66f };
    private static readonly float[] BlockCenters = { -44f, 0f, 44f };

    public readonly List<House> Houses = new();
    public Vector3 RoadPoint => new(RoadLines[1], 0, RoadLines[1]);
    public Vector3 PlayerSpawn;
    public Vector3 ImpactSite;
    public Vector3 Checkpoint;

    private readonly Node3D _root;
    private readonly RandomNumberGenerator _rng;

    private readonly StandardMaterial3D _grass = Build.Mat(new Color(0.22f, 0.28f, 0.17f));
    private readonly StandardMaterial3D _asphalt = Build.Mat(new Color(0.12f, 0.12f, 0.13f));
    private readonly StandardMaterial3D _paint = Build.Mat(new Color(0.75f, 0.7f, 0.45f));
    private readonly StandardMaterial3D _floor = Build.Mat(new Color(0.42f, 0.32f, 0.22f));
    private readonly StandardMaterial3D _roof = Build.Mat(new Color(0.2f, 0.16f, 0.15f));
    private readonly StandardMaterial3D _glass = Build.Transparent(new Color(0.5f, 0.7f, 0.85f, 0.35f));
    private readonly StandardMaterial3D _bark = Build.Mat(new Color(0.25f, 0.18f, 0.12f));
    private readonly StandardMaterial3D _leaves = Build.Mat(new Color(0.15f, 0.24f, 0.12f));
    private readonly StandardMaterial3D _wood = Build.Mat(new Color(0.48f, 0.36f, 0.24f));
    private readonly StandardMaterial3D _white = Build.Mat(new Color(0.8f, 0.8f, 0.78f), 0.4f);
    private readonly StandardMaterial3D _fabric = Build.Mat(new Color(0.3f, 0.35f, 0.5f));
    private readonly Color[] _wallColors =
    {
        new(0.68f, 0.64f, 0.55f), new(0.55f, 0.6f, 0.62f), new(0.62f, 0.5f, 0.42f),
        new(0.5f, 0.55f, 0.45f), new(0.7f, 0.68f, 0.62f), new(0.58f, 0.45f, 0.45f),
    };

    public TownGenerator(Node3D root, RandomNumberGenerator rng)
    {
        _root = root;
        _rng = rng;
    }

    public void Generate()
    {
        BuildGround();
        BuildRoads();

        // Pick which block the visitors landed in and which house the player wakes up in.
        int impactBlock = _rng.RandiRange(0, 8);
        if (impactBlock == 4) impactBlock = 0; // never dead centre
        var houseCandidates = new List<Vector3>();

        int index = 0;
        foreach (float bx in BlockCenters)
        foreach (float bz in BlockCenters)
        {
            var center = new Vector3(bx, 0, bz);
            if (index++ == impactBlock)
            {
                BuildImpactSite(center);
                continue;
            }
            for (int lx = -1; lx <= 1; lx += 2)
            for (int lz = -1; lz <= 1; lz += 2)
            {
                var lot = center + new Vector3(lx * 9f, 0, lz * 9f);
                float roll = _rng.Randf();
                if (roll < 0.68f)
                    houseCandidates.Add(BuildHouse(lot, lx, lz));
                else if (roll < 0.84f)
                    BuildShedYard(lot);
                else
                    BuildPark(lot);
            }
        }

        // Spawn in the house farthest from the impact site: you have a little time.
        PlayerSpawn = houseCandidates.Count > 0 ? houseCandidates[0] : Vector3.Zero;
        float best = -1;
        foreach (var h in houseCandidates)
        {
            float d = h.DistanceTo(ImpactSite);
            if (d > best) { best = d; PlayerSpawn = h; }
        }

        BuildStreetFurniture();
        BuildCheckpoint();
        BuildBorder();
    }

    // ---------------------------------------------------------------- ground & roads

    private void BuildGround()
    {
        Build.StaticBox(_root, new Vector3(HalfSize * 2 + 20, 1, HalfSize * 2 + 20), new Vector3(0, -0.5f, 0), _grass);
    }

    private void BuildRoads()
    {
        float len = HalfSize * 2 + 20;
        foreach (float r in RoadLines)
        {
            Build.Box(_root, new Vector3(8, 0.02f, len), new Vector3(r, 0.01f, 0), _asphalt, false);
            Build.Box(_root, new Vector3(len, 0.02f, 8), new Vector3(0, 0.012f, r), _asphalt, false);
            for (float t = -len / 2; t < len / 2; t += 6f)
            {
                Build.Box(_root, new Vector3(0.15f, 0.025f, 2.5f), new Vector3(r, 0.02f, t), _paint, false);
                Build.Box(_root, new Vector3(2.5f, 0.025f, 0.15f), new Vector3(t, 0.022f, r), _paint, false);
            }
        }
    }

    private void BuildBorder()
    {
        // Dense tree line + invisible wall: there is nowhere to run.
        float edge = HalfSize + 6;
        var invisible = new StaticBody3D { CollisionLayer = Layers.World };
        _root.AddChild(invisible);
        foreach (var (pos, size) in new[]
        {
            (new Vector3(0, 2, -edge), new Vector3(edge * 2, 4, 1)),
            (new Vector3(0, 2, edge), new Vector3(edge * 2, 4, 1)),
            (new Vector3(-edge, 2, 0), new Vector3(1, 4, edge * 2)),
            (new Vector3(edge, 2, 0), new Vector3(1, 4, edge * 2)),
        })
            invisible.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });

        for (float t = -edge; t <= edge; t += 3.2f)
        {
            Tree(new Vector3(t + _rng.RandfRange(-1, 1), 0, -edge + _rng.RandfRange(-1.5f, 1.5f)));
            Tree(new Vector3(t + _rng.RandfRange(-1, 1), 0, edge + _rng.RandfRange(-1.5f, 1.5f)));
            Tree(new Vector3(-edge + _rng.RandfRange(-1.5f, 1.5f), 0, t + _rng.RandfRange(-1, 1)));
            Tree(new Vector3(edge + _rng.RandfRange(-1.5f, 1.5f), 0, t + _rng.RandfRange(-1, 1)));
        }
    }

    private void BuildStreetFurniture()
    {
        for (int i = 0; i < RoadLines.Length; i++)
        {
            float r = RoadLines[i];
            for (float t = -HalfSize + 8; t < HalfSize; t += 22f)
            {
                AddStreetLight(new Vector3(r + 4.6f, 0, t + 5), 0);
                AddStreetLight(new Vector3(t + 5, 0, r - 4.6f), -90);
            }
            // A few abandoned cars per road.
            for (int c = 0; c < 3; c++)
            {
                float along = _rng.RandfRange(-HalfSize + 5, HalfSize - 5);
                if (Mathf.Abs(along - RoadLines[_rng.RandiRange(0, 3)]) < 6) continue;
                bool vertical = _rng.Randf() < 0.5f;
                var pos = vertical ? new Vector3(r + _rng.RandfRange(-2.2f, 2.2f), 0, along) : new Vector3(along, 0, r + _rng.RandfRange(-2.2f, 2.2f));
                Car(pos, (vertical ? 0 : 90) + _rng.RandfRange(-25, 25), police: _rng.Randf() < 0.22f);
            }
        }
    }

    private void AddStreetLight(Vector3 pos, float yawDeg)
    {
        var lamp = new StreetLight { Working = _rng.Randf() < 0.6f, RotationDegrees = new Vector3(0, yawDeg, 0) };
        _root.AddChild(lamp);
        lamp.Position = pos;
    }

    // ---------------------------------------------------------------- houses

    /// <summary>Builds a house on a lot and returns a safe interior point.</summary>
    private Vector3 BuildHouse(Vector3 lot, int lx, int lz)
    {
        float w = _rng.RandfRange(9f, 13f);
        float d = _rng.RandfRange(8f, 11f);
        var c = lot + new Vector3(_rng.RandfRange(-1f, 1f), 0, _rng.RandfRange(-1f, 1f));
        float x0 = c.X - w / 2, x1 = c.X + w / 2, z0 = c.Z - d / 2, z1 = c.Z + d / 2;
        var wallMat = Build.Mat(_wallColors[_rng.RandiRange(0, _wallColors.Length - 1)]);

        var house = new Node3D { Name = "House" };
        _root.AddChild(house);

        // Floor
        Build.Box(house, new Vector3(w, 0.04f, d), new Vector3(c.X, 0.02f, c.Z), _floor, false);

        // Exterior door faces the street side of the lot.
        bool doorOnX = _rng.Randf() < 0.5f; // door on an east/west wall?
        float doorOffsetX = _rng.RandfRange(-0.8f, 0.8f);
        float doorOffsetZ = _rng.RandfRange(-0.8f, 0.8f);

        // North (z0) and south (z1) walls run along X.
        Wall(house, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), !doorOnX && lz < 0 ? w / 2 + doorOffsetX : null, wallMat, true);
        Wall(house, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), !doorOnX && lz > 0 ? w / 2 + doorOffsetX : null, wallMat, true);
        // West (x0) and east (x1) walls run along Z.
        Wall(house, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), doorOnX && lx < 0 ? d / 2 + doorOffsetZ : null, wallMat, true);
        Wall(house, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), doorOnX && lx > 0 ? d / 2 + doorOffsetZ : null, wallMat, true);

        // Interior partition with an open doorway. It runs parallel to the wall holding the front door,
        // so it can never end inside the doorway and seal the house off.
        bool splitX = doorOnX;
        float split = splitX ? c.X + _rng.RandfRange(-1f, 1f) : c.Z + _rng.RandfRange(-1f, 1f);
        if (splitX)
            Wall(house, new Vector3(split, 0, z0), new Vector3(split, 0, z1), d / 2 + _rng.RandfRange(-0.8f, 0.8f), wallMat, false, interiorGap: true);
        else
            Wall(house, new Vector3(x0, 0, split), new Vector3(x1, 0, split), w / 2 + _rng.RandfRange(-0.8f, 0.8f), wallMat, false, interiorGap: true);

        // Rooms: (minX, minZ, maxX, maxZ) inner rects.
        float m = WallThick / 2 + 0.05f;
        Rect2 roomA, roomB;
        if (splitX)
        {
            roomA = new Rect2(x0 + m, z0 + m, split - x0 - 2 * m, d - 2 * m);
            roomB = new Rect2(split + m, z0 + m, x1 - split - 2 * m, d - 2 * m);
        }
        else
        {
            roomA = new Rect2(x0 + m, z0 + m, w - 2 * m, split - z0 - 2 * m);
            roomB = new Rect2(x0 + m, split + m, w - 2 * m, z1 - split - 2 * m);
        }
        if (_rng.Randf() < 0.5f) (roomA, roomB) = (roomB, roomA);
        FurnishKitchen(house, roomA);
        FurnishBedroom(house, roomB);

        // Roof (hidden while the player is inside, but it still casts shadow).
        var roof = Build.Box(house, new Vector3(w + 0.5f, 0.25f, d + 0.5f), new Vector3(c.X, WallHeight + 0.12f, c.Z), _roof);
        var houseInfo = new House { Footprint = new Rect2(x0, z0, w, d), Roof = roof };
        houseInfo.RoomCenters.Add(new Vector3(roomA.GetCenter().X, 0, roomA.GetCenter().Y));
        houseInfo.RoomCenters.Add(new Vector3(roomB.GetCenter().X, 0, roomB.GetCenter().Y));
        Houses.Add(houseInfo);

        // A tree or two in the yard.
        for (int i = 0; i < 2; i++)
        {
            var p = lot + new Vector3(_rng.RandfRange(-8, 8), 0, _rng.RandfRange(-8, 8));
            if (Mathf.Abs(p.X - c.X) > w / 2 + 1.5f || Mathf.Abs(p.Z - c.Z) > d / 2 + 1.5f) Tree(p);
        }

        var center = roomA.GetCenter();
        return new Vector3(center.X, 0.1f, center.Y);
    }

    /// <summary>
    /// Builds an axis-aligned wall from a to b, optionally with a door gap centred at distance gapAt along it.
    /// </summary>
    private void Wall(Node3D parent, Vector3 a, Vector3 b, float? gapAt, Material mat, bool exterior, bool interiorGap = false)
    {
        var dir = (b - a).Normalized();
        float length = a.DistanceTo(b);
        bool alongX = Mathf.Abs(dir.X) > 0.5f;
        var body = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
        parent.AddChild(body);

        void Segment(float from, float to)
        {
            if (to - from < 0.05f) return;
            // Extend the wall's outer ends by half a thickness so corners close up,
            // but never into a doorway (that would narrow it and cut off the navmesh).
            float f = from <= 0.001f ? from - WallThick / 2 : from;
            float e = to >= length - 0.001f ? to + WallThick / 2 : to;
            float len = e - f;
            var mid = a + dir * ((f + e) / 2f) + Vector3.Up * (WallHeight / 2);
            var size = alongX ? new Vector3(len, WallHeight, WallThick) : new Vector3(WallThick, WallHeight, len);
            Build.SolidBox(body, size, mid, mat);
            if (exterior && len > 3.2f && _rng.Randf() < 0.85f)
            {
                var winPos = a + dir * ((from + to) / 2f) + Vector3.Up * 1.5f;
                var winSize = alongX ? new Vector3(1.4f, 1.0f, WallThick + 0.04f) : new Vector3(WallThick + 0.04f, 1.0f, 1.4f);
                Build.Box(parent, winSize, winPos, _glass, false);
            }
        }

        if (gapAt is float g)
        {
            float half = Door.Width / 2f + 0.05f;
            Segment(0, g - half);
            Segment(g + half, length);
            // Lintel (visual only).
            var lintel = a + dir * g + Vector3.Up * (2.1f + (WallHeight - 2.1f) / 2);
            Build.Box(parent, alongX ? new Vector3(half * 2, WallHeight - 2.1f, WallThick) : new Vector3(WallThick, WallHeight - 2.1f, half * 2), lintel, mat);

            if (!interiorGap)
            {
                var door = new Door();
                parent.AddChild(door);
                door.Position = a + dir * (g - Door.Width / 2f);
                door.Rotation = new Vector3(0, Mathf.Atan2(-dir.Z, dir.X), 0);
            }
        }
        else Segment(0, length);
    }

    private void FurnishKitchen(Node3D house, Rect2 room)
    {
        var corners = Corners(room, 0.55f);
        Furniture(house, corners[0], new Vector3(0.9f, 1.9f, 0.8f), _white, "Fridge", "fridge");
        Furniture(house, corners[1], new Vector3(1.0f, 0.95f, 0.7f), _wood, "Kitchen Cabinet", "kitchen");
        if (_rng.Randf() < 0.7f) Furniture(house, corners[2], new Vector3(0.8f, 0.95f, 0.6f), _wood, "Drawer", "cabinet");
        // Table tucked into the last corner, clear of the doorways.
        var tableAt = Corners(room, 0.75f)[3];
        Build.StaticBox(house, new Vector3(1.0f, 0.75f, 0.8f), new Vector3(tableAt.X, 0.375f, tableAt.Y), _wood);
        if (_rng.Randf() < 0.4f)
        {
            var note = new Readable { Title = "Note", Text = Readable.HouseNotes[_rng.RandiRange(0, Readable.HouseNotes.Length - 1)] };
            house.AddChild(note);
            note.Position = new Vector3(tableAt.X, 0.76f, tableAt.Y);
        }
    }

    private void FurnishBedroom(Node3D house, Rect2 room)
    {
        var corners = Corners(room, 0.85f);
        var bedPos = corners[3];
        Build.StaticBox(house, new Vector3(1.4f, 0.5f, 1.4f), new Vector3(bedPos.X, 0.25f, bedPos.Y), _fabric);
        Build.Box(house, new Vector3(1.2f, 0.12f, 0.4f), new Vector3(bedPos.X, 0.56f, bedPos.Y - 0.45f), _white);
        corners = Corners(room, 0.5f);
        Furniture(house, corners[0], new Vector3(1.0f, 2.0f, 0.6f), _wood, "Wardrobe", "wardrobe");
        Furniture(house, corners[1], new Vector3(0.6f, 0.9f, 0.4f), _white, "Medicine Cabinet", "cabinet");
        if (_rng.Randf() < 0.22f)
            Furniture(house, corners[2], new Vector3(0.7f, 1.4f, 0.6f), Build.Mat(new Color(0.15f, 0.17f, 0.15f), 0.4f, 0.7f), "Gun Safe", "gunsafe");
    }

    private static Vector2[] Corners(Rect2 r, float inset)
    {
        return new[]
        {
            new Vector2(r.Position.X + inset, r.Position.Y + inset),
            new Vector2(r.End.X - inset, r.Position.Y + inset),
            new Vector2(r.Position.X + inset, r.End.Y - inset),
            new Vector2(r.End.X - inset, r.End.Y - inset),
        };
    }

    private void Furniture(Node3D parent, Vector2 at, Vector3 size, Material mat, string name, string loot)
    {
        Build.StaticBox(parent, size, new Vector3(at.X, size.Y / 2, at.Y), mat);
        AddContainer(parent, new Vector3(at.X, 0, at.Y), name, loot);
    }

    private void AddContainer(Node3D parent, Vector3 pos, string name, string loot)
    {
        var container = new LootContainer { DisplayName = name };
        container.Items.AddRange(ItemDb.RollLoot(loot, _rng));
        parent.AddChild(container);
        container.Position = pos;
    }

    // ---------------------------------------------------------------- yards, parks, props

    private void BuildShedYard(Vector3 lot)
    {
        var c = lot + new Vector3(_rng.RandfRange(-3, 3), 0, _rng.RandfRange(-3, 3));
        var mat = Build.Mat(new Color(0.4f, 0.33f, 0.26f));
        // Three walls, open front.
        Build.StaticBox(_root, new Vector3(3.2f, 2.2f, 0.15f), c + new Vector3(0, 1.1f, -1.5f), mat);
        Build.StaticBox(_root, new Vector3(0.15f, 2.2f, 3f), c + new Vector3(-1.6f, 1.1f, 0), mat);
        Build.StaticBox(_root, new Vector3(0.15f, 2.2f, 3f), c + new Vector3(1.6f, 1.1f, 0), mat);
        Build.Box(_root, new Vector3(3.6f, 0.12f, 3.4f), c + new Vector3(0, 2.25f, 0), _roof);
        Build.StaticBox(_root, new Vector3(1.4f, 0.9f, 0.6f), c + new Vector3(0, 0.45f, -1.05f), _wood);
        AddContainer(_root, c + new Vector3(0, 0, -0.9f), "Tool Shelf", "shed");
        for (int i = 0; i < 3; i++) Tree(lot + new Vector3(_rng.RandfRange(-8, 8), 0, _rng.RandfRange(-8, 8)), c, 3f);
    }

    private void BuildPark(Vector3 lot)
    {
        for (int i = 0; i < 7; i++) Tree(lot + new Vector3(_rng.RandfRange(-8, 8), 0, _rng.RandfRange(-8, 8)));
        // A bench.
        Build.StaticBox(_root, new Vector3(1.8f, 0.45f, 0.5f), lot + new Vector3(0, 0.225f, 0), _wood);
    }

    private void Tree(Vector3 pos, Vector3? avoid = null, float avoidRadius = 0)
    {
        if (avoid is Vector3 a && pos.DistanceTo(a) < avoidRadius) return;
        float h = _rng.RandfRange(3f, 5.5f);
        var body = new StaticBody3D { CollisionLayer = Layers.World };
        _root.AddChild(body);
        body.Position = pos;
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.25f, Height = h }, Position = new Vector3(0, h / 2, 0) });
        Build.Mesh(body, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.22f, Height = h }, new Vector3(0, h / 2, 0), _bark);
        float r = _rng.RandfRange(1.2f, 2f);
        Build.Mesh(body, new SphereMesh { Radius = r, Height = r * 1.6f }, new Vector3(0, h, 0), _leaves);
    }

    private void Car(Vector3 pos, float yawDeg, bool police = false)
    {
        var body = new StaticBody3D { CollisionLayer = Layers.World };
        _root.AddChild(body);
        body.Position = pos;
        body.RotationDegrees = new Vector3(0, yawDeg, 0);
        var paint = police ? Build.Mat(new Color(0.08f, 0.08f, 0.1f), 0.4f, 0.4f)
            : Build.Mat(new Color(_rng.RandfRange(0.15f, 0.6f), _rng.RandfRange(0.15f, 0.4f), _rng.RandfRange(0.15f, 0.5f)), 0.5f, 0.3f);
        Build.SolidBox(body, new Vector3(1.8f, 0.8f, 4.2f), new Vector3(0, 0.6f, 0), paint);
        if (police)
        {
            Build.Box(body, new Vector3(1.82f, 0.3f, 1.6f), new Vector3(0, 0.75f, 0), Build.Mat(new Color(0.85f, 0.85f, 0.85f)));
            Build.Box(body, new Vector3(0.5f, 0.12f, 0.25f), new Vector3(-0.3f, 1.66f, -0.2f), Build.Mat(new Color(0.5f, 0.05f, 0.05f)));
            Build.Box(body, new Vector3(0.5f, 0.12f, 0.25f), new Vector3(0.3f, 1.66f, -0.2f), Build.Mat(new Color(0.05f, 0.1f, 0.5f)));
        }
        Build.Box(body, new Vector3(1.6f, 0.6f, 2.0f), new Vector3(0, 1.3f, -0.2f), Build.Transparent(new Color(0.1f, 0.12f, 0.15f, 0.8f)));
        var tire = Build.Mat(new Color(0.05f, 0.05f, 0.05f));
        foreach (var (x, z) in new[] { (-0.85f, 1.3f), (0.85f, 1.3f), (-0.85f, -1.3f), (0.85f, -1.3f) })
            Build.Mesh(body, new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.35f, Height = 0.25f }, new Vector3(x, 0.35f, z), tire)
                .RotationDegrees = new Vector3(0, 0, 90);
        var trunk = new LootContainer { DisplayName = police ? "Police Cruiser Trunk" : "Car Trunk" };
        trunk.Items.AddRange(ItemDb.RollLoot(police ? "police" : "car", _rng));
        body.AddChild(trunk);
        trunk.Position = new Vector3(0, 0, 2.5f);
    }

    // ---------------------------------------------------------------- the abandoned checkpoint

    private static readonly string[] RadioLogs =
    {
        "FIELD RADIO LOG. 0340: Lost contact with battalion. 0410: Lost contact with brigade. 0500: No response on any federal net. Holding position.",
        "FIELD RADIO LOG. Command says hold. Command has said nothing else for nine hours. Sgt. thinks there is no command anymore.",
        "FIELD RADIO LOG. Rounds don't do much against the big ones. Aim high. Aim for whatever they see with. God help us.",
    };

    private void BuildCheckpoint()
    {
        // At a crossroads away from where the player wakes up.
        Vector3 at = Vector3.Zero;
        for (int tries = 0; tries < 20; tries++)
        {
            at = new Vector3(RoadLines[_rng.RandiRange(1, 2)], 0, RoadLines[_rng.RandiRange(0, 3)]);
            if (at.DistanceTo(PlayerSpawn) > 35f && at.DistanceTo(ImpactSite) > 25f) break;
        }
        Checkpoint = at;
        var sand = Build.Mat(new Color(0.55f, 0.5f, 0.38f));
        var olive = Build.Mat(new Color(0.25f, 0.29f, 0.18f));
        // Sandbag walls with gaps.
        foreach (var (pos, size) in new[]
        {
            (new Vector3(-3.5f, 0.45f, -5f), new Vector3(4f, 0.9f, 0.8f)), (new Vector3(3.5f, 0.45f, -5f), new Vector3(4f, 0.9f, 0.8f)),
            (new Vector3(-3.5f, 0.45f, 5f), new Vector3(4f, 0.9f, 0.8f)), (new Vector3(3.5f, 0.45f, 5f), new Vector3(4f, 0.9f, 0.8f)),
            (new Vector3(-5.5f, 0.45f, 0f), new Vector3(0.8f, 0.9f, 4f)), (new Vector3(5.5f, 0.45f, 0f), new Vector3(0.8f, 0.9f, 4f)),
        })
            Build.StaticBox(_root, size, at + pos, sand);
        // Truck
        var truck = Build.StaticBox(_root, new Vector3(2.4f, 2.2f, 5.5f), at + new Vector3(8.5f, 1.1f, 2f), olive);
        truck.RotationDegrees = new Vector3(0, _rng.RandfRange(-15, 15), 0);
        // Tent
        Build.StaticBox(_root, new Vector3(3f, 1.8f, 2.5f), at + new Vector3(-8.5f, 0.9f, -2f), olive);
        // Crates
        for (int i = 0; i < 3; i++)
        {
            var p = at + new Vector3(-2f + i * 2f, 0, _rng.RandfRange(-1.5f, 1.5f));
            Build.StaticBox(_root, new Vector3(1.0f, 0.6f, 0.6f), p + Vector3.Up * 0.3f, olive);
            AddContainer(_root, p + new Vector3(0, 0, 0.55f), "Military Crate", "military");
        }
        var log = new Readable { Title = "Field Radio Log", Text = RadioLogs[_rng.RandiRange(0, RadioLogs.Length - 1)] };
        _root.AddChild(log);
        log.Position = at + new Vector3(0, 0.62f, 2.8f);
        Build.StaticBox(_root, new Vector3(0.8f, 0.6f, 0.5f), at + new Vector3(0, 0.3f, 2.8f), olive);
        // A dead floodlight.
        Build.Mesh(_root, new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 3f }, at + new Vector3(4f, 1.5f, -3.5f), olive);
    }

    // ---------------------------------------------------------------- the landing site

    private void BuildImpactSite(Vector3 center)
    {
        ImpactSite = center;
        var scorch = Build.Mat(new Color(0.06f, 0.06f, 0.05f));
        Build.Mesh(_root, new CylinderMesh { TopRadius = 16f, BottomRadius = 16f, Height = 0.03f }, center + Vector3.Up * 0.02f, scorch, false);

        // The object: a tilted, dark monolith with veins of light. Nobody knows what it is.
        var obj = new StaticBody3D { CollisionLayer = Layers.World };
        _root.AddChild(obj);
        obj.Position = center;
        obj.RotationDegrees = new Vector3(_rng.RandfRange(-14, 14), _rng.RandfRange(0, 360), _rng.RandfRange(-14, 14));
        var hull = Build.Mat(new Color(0.05f, 0.06f, 0.07f), 0.15f, 0.9f);
        Build.SolidBox(obj, new Vector3(3.5f, 7f, 2.2f), new Vector3(0, 2.2f, 0), hull);
        var vein = Build.Glow(new Color(0.35f, 1f, 0.7f), 3f);
        for (int i = 0; i < 6; i++)
            Build.Box(obj, new Vector3(3.55f, 0.05f, 2.25f), new Vector3(0, 0.5f + i * 1.0f + _rng.RandfRange(-0.2f, 0.2f), 0), vein, false);
        obj.AddChild(new OmniLight3D { LightColor = new Color(0.35f, 1f, 0.7f), OmniRange = 18f, LightEnergy = 1.6f, Position = new Vector3(0, 3, 0) });

        // Debris and craters
        for (int i = 0; i < 14; i++)
        {
            var p = center + new Vector3(_rng.RandfRange(-13, 13), 0, _rng.RandfRange(-13, 13));
            if (p.DistanceTo(center) < 4) continue;
            var size = new Vector3(_rng.RandfRange(0.4f, 1.6f), _rng.RandfRange(0.2f, 0.9f), _rng.RandfRange(0.4f, 1.6f));
            var rock = Build.StaticBox(_root, size, p + Vector3.Up * size.Y / 2, hull);
            rock.RotationDegrees = new Vector3(_rng.RandfRange(-20, 20), _rng.RandfRange(0, 360), _rng.RandfRange(-20, 20));
        }
        // Burnt-out trees ring the clearing.
        for (int i = 0; i < 10; i++)
        {
            float ang = _rng.RandfRange(0, Mathf.Tau);
            Tree(center + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * _rng.RandfRange(15, 18));
        }
    }
}
