using System.Collections.Generic;
using Godot;

namespace FadedLion;

/// <summary>
/// Builds a creature out of primitives from the species genome and animates it procedurally.
/// No two runs look alike.
/// </summary>
public partial class AlienVisual : Node3D
{
    private AlienSpecies _s;
    private Node3D _root;
    private readonly List<(Node3D node, float phase, float amp, int axis)> _swingers = new();
    private readonly List<(Node3D node, float phase)> _pulsers = new();
    private readonly List<StandardMaterial3D> _materials = new();
    private MeshInstance3D _disguise;
    private float _t;
    private float _alpha = 1f;

    public float AnimSpeed = 1f;   // driven by movement speed
    public bool Frozen;            // stops animation (e.g. when watched)

    public void Build(AlienSpecies species, RandomNumberGenerator rng)
    {
        _s = species;
        _root = new Node3D();
        AddChild(_root);
        _root.Scale = Vector3.One * species.Scale;

        var skin = Track(new StandardMaterial3D { AlbedoColor = species.SkinColor, Roughness = 0.35f, Metallic = 0.1f, RimEnabled = true, Rim = 0.6f });
        var dark = Track(new StandardMaterial3D { AlbedoColor = species.SkinColor.Darkened(0.5f), Roughness = 0.6f });
        var eye = Track(new StandardMaterial3D { AlbedoColor = species.EyeColor, EmissionEnabled = true, Emission = species.EyeColor, EmissionEnergyMultiplier = 4f });

        switch (species.Plan)
        {
            case BodyPlan.Biped: BuildBiped(skin, dark, eye); break;
            case BodyPlan.Quadruped: BuildQuadruped(skin, dark, eye); break;
            case BodyPlan.Floater: BuildFloater(skin, dark, eye, rng); break;
            case BodyPlan.Insectoid: BuildInsectoid(skin, dark, eye); break;
            case BodyPlan.Amorphous: BuildAmorphous(skin, dark, eye, rng); break;
            case BodyPlan.Tripod: BuildTripod(skin, dark, eye); break;
        }

        // Mimic disguise: an ordinary-looking crate.
        _disguise = FadedLion.Build.Box(this, new Vector3(0.9f, 0.8f, 0.9f), new Vector3(0, 0.4f, 0), FadedLion.Build.Mat(new Color(0.45f, 0.35f, 0.22f)));
        _disguise.Visible = false;

        _t = rng.Randf() * 10f;
    }

    private StandardMaterial3D Track(StandardMaterial3D m)
    {
        _materials.Add(m);
        return m;
    }

    private MeshInstance3D Part(Node parent, Mesh mesh, Vector3 pos, Material mat, Vector3? rotDeg = null, Vector3? scale = null)
    {
        var mi = FadedLion.Build.Mesh(parent, mesh, pos, mat);
        if (rotDeg is Vector3 r) mi.RotationDegrees = r;
        if (scale is Vector3 s) mi.Scale = s;
        return mi;
    }

    private Node3D Pivot(Node parent, Vector3 pos)
    {
        var p = new Node3D { Position = pos };
        parent.AddChild(p);
        return p;
    }

    private void Eyes(Node3D head, Vector3 center, float spread, float radius, Material mat)
    {
        int n = _s.EyeCount;
        for (int i = 0; i < n; i++)
        {
            float row = n > 4 ? (i % 2 == 0 ? 0.05f : -0.05f) : 0f;
            float x = n == 1 ? 0 : Mathf.Lerp(-spread, spread, i / (float)(n - 1));
            Part(head, new SphereMesh { Radius = radius, Height = radius * 2 }, center + new Vector3(x, row, 0), mat);
        }
    }

    // ------------------------------------------------------------ body plans (all face -Z)

    private void BuildBiped(Material skin, Material dark, Material eye)
    {
        Part(_root, new CapsuleMesh { Radius = 0.17f, Height = 0.95f }, new Vector3(0, 1.45f, 0), skin, null, new Vector3(1.1f, 1, 0.7f));
        var head = Pivot(_root, new Vector3(0, 2.05f, -0.05f));
        Part(head, new SphereMesh { Radius = 0.2f, Height = 0.4f }, Vector3.Zero, skin, null, new Vector3(0.8f, 1.5f, 1.1f));
        Eyes(head, new Vector3(0, 0.08f, -0.2f), 0.1f, 0.04f, eye);
        _swingers.Add((head, 0f, 0.15f, 2));
        foreach (int side in new[] { -1, 1 })
        {
            var leg = Pivot(_root, new Vector3(0.12f * side, 1.0f, 0));
            Part(leg, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.035f, Height = 1.0f }, new Vector3(0, -0.5f, 0), dark);
            _swingers.Add((leg, side * Mathf.Pi / 2f, 0.5f, 0));
            var arm = Pivot(_root, new Vector3(0.25f * side, 1.85f, 0));
            Part(arm, new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.02f, Height = 1.35f }, new Vector3(0, -0.67f, 0), skin);
            Part(arm, new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.0f, Height = 0.25f }, new Vector3(0.02f * side, -1.42f, -0.04f), dark);
            _swingers.Add((arm, -side * Mathf.Pi / 2f, 0.35f, 0));
        }
    }

    private void BuildQuadruped(Material skin, Material dark, Material eye)
    {
        Part(_root, new CapsuleMesh { Radius = 0.3f, Height = 1.5f }, new Vector3(0, 0.95f, 0), skin, new Vector3(90, 0, 0));
        var head = Pivot(_root, new Vector3(0, 1.05f, -0.9f));
        Part(head, new SphereMesh { Radius = 0.22f, Height = 0.44f }, Vector3.Zero, skin, null, new Vector3(1, 0.8f, 1.5f));
        Part(head, new BoxMesh { Size = new Vector3(0.25f, 0.06f, 0.3f) }, new Vector3(0, -0.12f, -0.2f), dark);
        Eyes(head, new Vector3(0, 0.07f, -0.28f), 0.13f, 0.04f, eye);
        _swingers.Add((head, 0.5f, 0.12f, 0));
        int i = 0;
        foreach (float z in new[] { -0.55f, 0.55f })
        foreach (int side in new[] { -1, 1 })
        {
            var leg = Pivot(_root, new Vector3(0.24f * side, 0.85f, z));
            Part(leg, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.03f, Height = 0.9f }, new Vector3(0, -0.42f, 0), dark);
            _swingers.Add((leg, (i++ % 2 == 0 ? 0 : Mathf.Pi) + (z > 0 ? Mathf.Pi : 0), 0.6f, 0));
        }
        var tail = Pivot(_root, new Vector3(0, 1.0f, 0.8f));
        Part(tail, new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.01f, Height = 1f }, new Vector3(0, 0, 0.5f), skin, new Vector3(90, 0, 0));
        _swingers.Add((tail, 0, 0.5f, 1));
    }

    private void BuildFloater(Material skin, Material dark, Material eye, RandomNumberGenerator rng)
    {
        var core = Pivot(_root, new Vector3(0, 1.8f, 0));
        Part(core, new SphereMesh { Radius = 0.45f, Height = 0.8f }, Vector3.Zero, skin);
        Eyes(core, new Vector3(0, 0.05f, -0.42f), 0.25f, 0.06f, eye);
        _pulsers.Add((core, 0));
        var ring = Pivot(core, Vector3.Zero);
        Part(ring, new TorusMesh { InnerRadius = 0.6f, OuterRadius = 0.66f }, Vector3.Zero, eye, new Vector3(70, 0, 0));
        _swingers.Add((ring, 0, 3f, 1));
        int count = rng.RandiRange(5, 9);
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count * Mathf.Tau;
            var tendril = Pivot(core, new Vector3(Mathf.Cos(a) * 0.3f, -0.3f, Mathf.Sin(a) * 0.3f));
            Part(tendril, new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.005f, Height = 1.5f }, new Vector3(0, -0.75f, 0), dark);
            _swingers.Add((tendril, a, 0.35f, i % 2 == 0 ? 0 : 2));
        }
    }

    private void BuildInsectoid(Material skin, Material dark, Material eye)
    {
        for (int i = 0; i < 3; i++)
            _pulsers.Add((Part(_root, new SphereMesh { Radius = 0.32f - i * 0.04f, Height = 0.5f }, new Vector3(0, 0.6f, -0.35f + i * 0.45f), i == 1 ? dark : skin), i));
        var head = Pivot(_root, new Vector3(0, 0.7f, -0.75f));
        Part(head, new SphereMesh { Radius = 0.2f, Height = 0.35f }, Vector3.Zero, skin);
        Eyes(head, new Vector3(0, 0.05f, -0.17f), 0.12f, 0.035f, eye);
        foreach (int side in new[] { -1, 1 })
        {
            var mandible = Pivot(head, new Vector3(0.08f * side, -0.08f, -0.15f));
            Part(mandible, new CylinderMesh { TopRadius = 0.0f, BottomRadius = 0.03f, Height = 0.25f }, new Vector3(0, 0, -0.12f), dark, new Vector3(90, 0, 0));
            _swingers.Add((mandible, side, 0.4f, 1));
        }
        for (int i = 0; i < 6; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            var leg = Pivot(_root, new Vector3(0.25f * side, 0.6f, -0.4f + (i / 2) * 0.4f));
            Part(leg, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.015f, Height = 0.9f }, new Vector3(0.3f * side, -0.3f, 0), dark, new Vector3(0, 0, 45 * side));
            _swingers.Add((leg, i * 1.3f, 0.45f, 1));
        }
    }

    private void BuildAmorphous(Material skin, Material dark, Material eye, RandomNumberGenerator rng)
    {
        var mass = Pivot(_root, Vector3.Zero);
        for (int i = 0; i < 7; i++)
        {
            float r = rng.RandfRange(0.3f, 0.55f);
            var blob = Part(mass, new SphereMesh { Radius = r, Height = r * 2 }, new Vector3(rng.RandfRange(-0.35f, 0.35f), r + rng.RandfRange(0, 0.4f), rng.RandfRange(-0.35f, 0.35f)), i % 3 == 0 ? dark : skin);
            _pulsers.Add((blob, i * 0.9f));
        }
        for (int i = 0; i < Mathf.Max(1, _s.EyeCount); i++)
        {
            var e = Part(mass, new SphereMesh { Radius = 0.05f, Height = 0.1f }, new Vector3(rng.RandfRange(-0.4f, 0.4f), rng.RandfRange(0.5f, 1.1f), rng.RandfRange(-0.55f, -0.3f)), eye);
            _pulsers.Add((e, i));
        }
        _swingers.Add((mass, 0, 0.12f, 1));
    }

    private void BuildTripod(Material skin, Material dark, Material eye)
    {
        var body = Pivot(_root, new Vector3(0, 2.7f, 0));
        Part(body, new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.5f, Height = 0.45f }, Vector3.Zero, skin);
        Part(body, new SphereMesh { Radius = 0.3f, Height = 0.4f }, new Vector3(0, 0.25f, 0), dark);
        Eyes(body, new Vector3(0, 0, -0.42f), 0.25f, 0.06f, eye);
        _swingers.Add((body, 0, 0.08f, 2));
        for (int i = 0; i < 3; i++)
        {
            float a = i / 3f * Mathf.Tau;
            var leg = Pivot(_root, new Vector3(Mathf.Cos(a) * 0.3f, 2.6f, Mathf.Sin(a) * 0.3f));
            leg.Rotation = new Vector3(0, -a, 0);
            var inner = Pivot(leg, Vector3.Zero);
            Part(inner, new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.015f, Height = 2.8f }, new Vector3(0.35f, -1.35f, 0), dark, new Vector3(0, 0, 14));
            _swingers.Add((inner, a * 2f, 0.25f, 2));
        }
        // Dangling feelers
        for (int i = 0; i < 3; i++)
        {
            var f = Pivot(body, new Vector3((i - 1) * 0.15f, -0.2f, -0.1f));
            Part(f, new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.005f, Height = 1.2f }, new Vector3(0, -0.6f, 0), skin);
            _swingers.Add((f, i, 0.3f, 0));
        }
    }

    // ------------------------------------------------------------ runtime

    public override void _Process(double delta)
    {
        if (_root == null) return;
        if (!Frozen) _t += (float)delta * (1f + AnimSpeed * 3f);
        foreach (var (node, phase, amp, axis) in _swingers)
        {
            float v = Mathf.Sin(_t * 2.2f + phase) * amp * (0.25f + AnimSpeed);
            var r = node.Rotation;
            if (axis == 0) r.X = v; else if (axis == 1) r.Y = v; else r.Z = v;
            node.Rotation = r;
        }
        foreach (var (node, phase) in _pulsers)
            node.Scale = Vector3.One * (1f + Mathf.Sin(_t * 1.6f + phase) * 0.06f);
        // Floaters bob.
        if (_s.Plan == BodyPlan.Floater && !Frozen)
            _root.Position = new Vector3(0, Mathf.Sin(_t * 0.9f) * 0.15f, 0);
    }

    public void SetDisguised(bool disguised)
    {
        _disguise.Visible = disguised;
        _root.Visible = !disguised;
    }

    /// <summary>Overall opacity for cloaking and dissolve effects.</summary>
    public void SetAlpha(float alpha)
    {
        alpha = Mathf.Clamp(alpha, 0f, 1f);
        if (Mathf.IsEqualApprox(alpha, _alpha)) return;
        _alpha = alpha;
        foreach (var m in _materials)
        {
            m.Transparency = alpha < 0.99f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled;
            var c = m.AlbedoColor;
            m.AlbedoColor = new Color(c.R, c.G, c.B, alpha);
        }
    }

    public void FlashHit()
    {
        var t = CreateTween();
        t.TweenProperty(this, "scale", new Vector3(1.12f, 0.9f, 1.12f), 0.05f);
        t.TweenProperty(this, "scale", Vector3.One, 0.12f);
    }
}
