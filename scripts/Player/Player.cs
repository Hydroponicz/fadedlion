using System.Linq;
using Godot;

namespace FadedLion;

public partial class Player : CharacterBody3D
{
    public const float WalkSpeed = 3.2f;
    public const float SprintSpeed = 5.6f;
    public const float SneakSpeed = 1.6f;
    public const float EyeHeight = 1.55f;
    public const float ViewHalfAngle = 62f;
    public const float FlashlightHalfAngle = 24f;
    public const float FlashlightRange = 20f;

    public readonly SurvivalStats Stats = new();
    public readonly Inventory Inventory = new();
    public Item Equipped { get; private set; }
    public bool FlashlightOn { get; private set; }
    public float Battery { get; private set; } = 70f;
    public bool Sneaking { get; private set; }
    public bool Sprinting { get; private set; }
    public bool Sleeping { get; private set; }
    public bool Dead { get; private set; }
    public Alien Grabber { get; private set; }
    public float Grip { get; private set; }
    public float StunTimer { get; private set; }
    public Vector3 Facing { get; private set; } = Vector3.Forward;
    public Vector3 AimPoint { get; private set; }
    public IInteractable Focus { get; private set; }
    public bool IsMoving => Velocity.Flat().Length() > 0.3f;

    private CameraRig _cam;
    private SpotLight3D _flashlight;
    private OmniLight3D _presence;
    private Node3D _visual;
    private Node3D _weaponPivot;
    private MeshInstance3D _weaponMesh;
    private float _attackCooldown;
    private float _stepTimer;
    private float _senseTimer;
    private float _darkPanicCap;
    private readonly MeshInstance3D[] _rings = new MeshInstance3D[4];
    private int _ringIndex;

    public void Setup(CameraRig cam) => _cam = cam;

    public override void _Ready()
    {
        CollisionLayer = Layers.Player;
        CollisionMask = Layers.World | Layers.Door | Layers.Alien;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.32f, Height = 1.75f }, Position = new Vector3(0, 0.875f, 0) });

        _visual = new Node3D();
        AddChild(_visual);
        var jacket = Build.Mat(new Color(0.55f, 0.42f, 0.25f));
        var skin = Build.Mat(new Color(0.85f, 0.68f, 0.55f));
        var jeans = Build.Mat(new Color(0.2f, 0.25f, 0.38f));
        // A faint see-through-walls silhouette so you never lose yourself behind geometry.
        var xray = Build.Transparent(new Color(0.45f, 0.8f, 1f, 0.16f), true);
        xray.DepthTest = BaseMaterial3D.DepthTestEnum.Inverted; // only drawn where something hides the player
        xray.RenderPriority = 10;
        jacket.NextPass = xray;
        jeans.NextPass = xray;

        Build.Mesh(_visual, new CapsuleMesh { Radius = 0.26f, Height = 0.9f }, new Vector3(0, 1.15f, 0), jacket);
        Build.Mesh(_visual, new CapsuleMesh { Radius = 0.2f, Height = 0.85f }, new Vector3(0, 0.45f, 0), jeans);
        Build.Mesh(_visual, new SphereMesh { Radius = 0.17f, Height = 0.36f }, new Vector3(0, 1.72f, 0), skin);
        Build.Box(_visual, new Vector3(0.38f, 0.45f, 0.18f), new Vector3(0, 1.2f, 0.25f), Build.Mat(new Color(0.25f, 0.3f, 0.2f))); // backpack
        Build.Box(_visual, new Vector3(0.12f, 0.05f, 0.1f), new Vector3(0, 1.75f, -0.17f), Build.Mat(new Color(0.15f, 0.12f, 0.1f))); // eyes/brow: shows facing

        _weaponPivot = new Node3D { Position = new Vector3(0.32f, 1.15f, -0.1f) };
        _visual.AddChild(_weaponPivot);
        _weaponMesh = Build.Box(_weaponPivot, new Vector3(0.07f, 0.07f, 0.9f), new Vector3(0, 0, -0.45f), Build.Mat(new Color(0.45f, 0.35f, 0.25f)));
        _weaponMesh.Visible = false;

        _flashlight = new SpotLight3D
        {
            Position = new Vector3(-0.2f, 1.3f, -0.3f),
            SpotRange = FlashlightRange,
            SpotAngle = FlashlightHalfAngle + 4,
            LightEnergy = 4f,
            LightColor = new Color(1f, 0.95f, 0.82f),
            ShadowEnabled = true,
            Visible = false,
        };
        _flashlight.RotationDegrees = new Vector3(-6, 0, 0);
        _visual.AddChild(_flashlight);

        _presence = new OmniLight3D { Position = new Vector3(0, 2.2f, 0), OmniRange = 3.5f, LightEnergy = 0.25f, LightColor = new Color(0.6f, 0.7f, 1f) };
        AddChild(_presence);

        var ringMat = Build.Transparent(new Color(1f, 1f, 1f, 0.5f), true);
        for (int i = 0; i < _rings.Length; i++)
        {
            _rings[i] = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.96f, OuterRadius = 1f, Rings = 48 }, MaterialOverride = ringMat.Duplicate() as Material, Visible = false, TopLevel = true };
            _rings[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(_rings[i]);
        }

        // Starting kit: you woke up with almost nothing.
        Inventory.Add(ItemDb.Create("water"));
        Inventory.Add(ItemDb.Create("chocolate"));
    }

    // ------------------------------------------------------------------ main loop

    public override void _PhysicsProcess(double delta)
    {
        if (Dead) return;
        float dt = (float)delta;
        var clock = Main.Instance.Clock;

        _attackCooldown -= dt;
        StunTimer = Mathf.Max(0, StunTimer - dt);
        UpdateAim();

        if (Sleeping)
        {
            Velocity = Vector3.Zero;
            Stats.Tick(clock.LastDeltaMinutes, dt, false, true);
            SleepChecks(dt);
            CheckDeath();
            return;
        }

        if (Grabber != null)
        {
            UpdateGrabbed(dt);
            Stats.Tick(clock.LastDeltaMinutes, dt, true, false);
            CheckDeath();
            return;
        }

        // Movement
        var input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        var dir = (_cam.Right * input.X - _cam.Forward * input.Y);
        if (dir.LengthSquared() > 1) dir = dir.Normalized();
        bool wantsSprint = Input.IsActionPressed("sprint") && dir != Vector3.Zero && !Sneaking;
        Sprinting = wantsSprint && Stats.Stamina > 1f;

        float speed = Sneaking ? SneakSpeed : Sprinting ? SprintSpeed : WalkSpeed;
        if (Stats.Fatigue > 85) speed *= 0.8f;
        if (Inventory.TotalWeight > Inventory.MaxWeight * 0.8f) speed *= 0.85f;
        if (Stats.Health < 25) speed *= 0.8f;
        if (StunTimer > 0) speed *= 0.35f;

        if (Sprinting) Stats.Stamina = Mathf.Max(0, Stats.Stamina - 16f * dt);

        var target = dir * speed;
        var v = Velocity;
        v.X = Mathf.MoveToward(v.X, target.X, 30f * dt);
        v.Z = Mathf.MoveToward(v.Z, target.Z, 30f * dt);
        v.Y = IsOnFloor() ? -0.5f : v.Y - 20f * dt;
        Velocity = v;
        MoveAndSlide();

        // Footsteps make noise.
        if (IsMoving)
        {
            _stepTimer -= dt;
            if (_stepTimer <= 0)
            {
                _stepTimer = Sprinting ? 0.32f : Sneaking ? 0.7f : 0.48f;
                float radius = Sprinting ? 15f : Sneaking ? 2.2f : 7f;
                NoiseSystem.Emit(GetTree(), GlobalPosition, radius, Sneaking ? NoiseKind.SneakStep : NoiseKind.Footstep, this);
            }
        }

        Stats.Tick(clock.LastDeltaMinutes, dt, Sprinting, false);
        UpdateFlashlight(dt);
        UpdateDarknessPanic(dt);
        UpdateFocus();
        HandleActions();
        CheckDeath();
    }

    private void UpdateAim()
    {
        var camera = _cam.Camera;
        var mouse = GetViewport().GetMousePosition();
        var from = camera.ProjectRayOrigin(mouse);
        var normal = camera.ProjectRayNormal(mouse);
        var hit = new Plane(Vector3.Up, 0f).IntersectsRay(from, normal);
        if (hit is Vector3 point)
        {
            AimPoint = point;
            var d = (point - GlobalPosition).Flat();
            if (d.LengthSquared() > 0.04f && Grabber == null && !Sleeping)
            {
                Facing = d.Normalized();
                _visual.Rotation = new Vector3(0, Mathf.Atan2(-Facing.X, -Facing.Z), 0);
            }
        }
    }

    private void HandleActions()
    {
        if (Input.IsActionJustPressed("sneak"))
        {
            Sneaking = !Sneaking;
            Main.Instance.Hud.Log(Sneaking ? "You crouch low and move quietly." : "You stand up.");
        }
        if (Input.IsActionJustPressed("flashlight")) ToggleFlashlight();
        if (Input.IsActionJustPressed("interact") && Focus != null) Focus.Interact(this);
        if (Input.IsActionJustPressed("shove")) Shove();
        if (Input.IsActionJustPressed("sleep")) TrySleep();
        if (Input.IsActionPressed("attack") && !Main.Instance.Hud.PointerOverUi) Attack();
    }

    // ------------------------------------------------------------------ perception

    /// <summary>
    /// Can the player currently see this point? Project-Zomboid-style view cone: you only see what's in front of you,
    /// in line of sight, and how far depends on light.
    /// </summary>
    public bool CanSee(Vector3 point, out bool viaFlashlight)
    {
        viaFlashlight = false;
        var eye = GlobalPosition + Vector3.Up * EyeHeight;
        var to = point - eye;
        float dist = to.Flat().Length();
        if (dist < 2.2f) return Build.LineOfSight(this, eye, point, new Godot.Collections.Array<Rid> { GetRid() }); // you can feel it, even behind you

        float angle = Mathf.RadToDeg(Facing.AngleTo(to.Flat().Normalized()));
        if (angle > ViewHalfAngle) return false;

        float daylight = Main.Instance.Clock.Daylight;
        float range = Mathf.Lerp(8f, 34f, daylight);
        if (InFlashlightCone(point, dist, angle))
        {
            range = Mathf.Max(range, FlashlightRange + 2f);
            viaFlashlight = true;
        }
        if (dist > range) return false;
        return Build.LineOfSight(this, eye, point, new Godot.Collections.Array<Rid> { GetRid() });
    }

    private bool InFlashlightCone(Vector3 point, float dist, float angle)
        => FlashlightOn && Battery > 0 && dist <= FlashlightRange && angle <= FlashlightHalfAngle;

    /// <summary>Is this point lit by the flashlight beam (with line of sight)?</summary>
    public bool InFlashlightBeam(Vector3 point)
    {
        if (!FlashlightOn || Battery <= 0 || Dead) return false;
        var eye = GlobalPosition + Vector3.Up * 1.3f;
        var to = (point - eye).Flat();
        float dist = to.Length();
        if (dist > FlashlightRange) return false;
        float angle = Mathf.RadToDeg(Facing.AngleTo(to.Normalized()));
        if (angle > FlashlightHalfAngle) return false;
        return Build.LineOfSight(this, eye, point, new Godot.Collections.Array<Rid> { GetRid() });
    }

    private void UpdateDarknessPanic(float dt)
    {
        // Darkness without a light slowly frays the nerves.
        if (Main.Instance.Clock.Daylight < 0.25f && !(FlashlightOn && Battery > 0))
        {
            _darkPanicCap = 35f;
            if (Stats.Panic < _darkPanicCap) Stats.AddPanic(3.2f * dt);
        }
    }

    // ------------------------------------------------------------------ flashlight

    public void ToggleFlashlight()
    {
        if (!FlashlightOn && Battery <= 0)
        {
            Main.Instance.Hud.Log("Click. Click. The battery is dead.", new Color(1, 0.6f, 0.4f));
            return;
        }
        FlashlightOn = !FlashlightOn;
        Main.Instance.Audio.Play(Sfx.Click);
    }

    private void UpdateFlashlight(float dt)
    {
        if (FlashlightOn)
        {
            Battery = Mathf.Max(0, Battery - 0.22f * dt);
            if (Battery <= 0)
            {
                FlashlightOn = false;
                Main.Instance.Hud.Log("The flashlight flickers and dies.", new Color(1, 0.6f, 0.4f));
            }
        }
        float flicker = Battery < 15 ? (GD.Randf() < 0.08f ? 0.2f : 1f) : 1f;
        _flashlight.Visible = FlashlightOn;
        _flashlight.LightEnergy = 4f * flicker * (_empFlicker > 0 && GD.Randf() < 0.5f ? 0.1f : 1f);
        _empFlicker = Mathf.Max(0, _empFlicker - dt);
        _presence.LightEnergy = Mathf.Lerp(0.3f, 0f, Main.Instance.Clock.Daylight);
    }

    private float _empFlicker;

    /// <summary>Alien interference: drains the battery and makes the light stutter.</summary>
    public bool ApplyEmp(float drain, float dt)
    {
        _empFlicker = 0.4f;
        if (!FlashlightOn) return false;
        Battery = Mathf.Max(0, Battery - drain * dt);
        return true;
    }

    // ------------------------------------------------------------------ interaction

    private void UpdateFocus()
    {
        IInteractable best = null;
        float bestScore = float.MaxValue;
        foreach (var node in GetTree().GetNodesInGroup(Groups.Interactable))
        {
            if (node is not IInteractable it || !it.CanInteract) continue;
            var to = (it.InteractPosition - GlobalPosition).Flat();
            float d = to.Length();
            if (d > 2.1f) continue;
            float facingBonus = d > 0.01f ? Facing.Dot(to / d) : 1f;
            float score = d - facingBonus * 0.8f;
            if (score < bestScore) { bestScore = score; best = it; }
        }
        Focus = best;
    }

    // ------------------------------------------------------------------ combat

    private void Attack()
    {
        if (_attackCooldown > 0) return;
        float damage = 7f, range = 1.3f, cooldown = 0.55f, stamina = 6f, knockback = 1.5f;
        if (Equipped != null)
        {
            damage = Equipped.Def.Damage;
            range = Equipped.Def.Range;
            cooldown = Equipped.Def.Cooldown;
            stamina = Equipped.Def.StaminaCost;
            knockback = Equipped.Def.Knockback;
        }
        if (Stats.Stamina < stamina * 0.5f)
        {
            _attackCooldown = 0.4f;
            Main.Instance.Hud.Log("You're too exhausted to swing.", new Color(0.8f, 0.8f, 0.8f));
            return;
        }
        if (Stats.Stamina < stamina) damage *= 0.5f;
        _attackCooldown = cooldown * (Stats.Fatigue > 80 ? 1.3f : 1f);
        Stats.Stamina = Mathf.Max(0, Stats.Stamina - stamina);
        SwingAnimation(cooldown);
        NoiseSystem.Emit(GetTree(), GlobalPosition, 9f, NoiseKind.Combat, this);

        // Shaky hands: panic makes you miss.
        float missChance = Stats.PanicNormalized * 0.4f + (Stats.Fatigue > 80 ? 0.1f : 0f);
        var targets = GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>()
            .Where(a => a.Alive && InArc(a.GlobalPosition, range + a.Radius, 65f))
            .OrderBy(a => a.GlobalPosition.DistanceTo(GlobalPosition))
            .Take(Equipped != null && Equipped.Def.Id == "axe" ? 2 : 1)
            .ToList();
        if (targets.Count == 0)
        {
            Main.Instance.Audio.Play(Sfx.Swing);
            return;
        }
        foreach (var alien in targets)
        {
            if (GD.Randf() < missChance)
            {
                Main.Instance.Hud.Log("Your hands are shaking - you miss!", new Color(0.9f, 0.6f, 1f));
                Main.Instance.Audio.Play(Sfx.Swing);
                continue;
            }
            alien.TakeDamage(damage, GlobalPosition, knockback, melee: true);
            Main.Instance.Audio.Play(Sfx.Hit, alien.GlobalPosition);
            _cam.Shake(0.4f);
        }
        if (Equipped != null)
        {
            Equipped.Durability--;
            if (Equipped.Durability <= 0)
            {
                Main.Instance.Hud.Log($"Your {Equipped.Def.Name} breaks!", new Color(1, 0.5f, 0.3f));
                Inventory.Remove(Equipped);
                Equip(null);
            }
        }
    }

    private bool InArc(Vector3 point, float range, float halfAngle)
    {
        var to = (point - GlobalPosition).Flat();
        if (to.Length() > range) return false;
        if (to.Length() < 0.5f) return true;
        return Mathf.RadToDeg(Facing.AngleTo(to.Normalized())) <= halfAngle;
    }

    private void SwingAnimation(float duration)
    {
        _weaponPivot.Rotation = new Vector3(0, 0.9f, 0);
        var t = CreateTween();
        t.TweenProperty(_weaponPivot, "rotation:y", -1.1f, Mathf.Min(0.18f, duration * 0.4f));
        t.TweenProperty(_weaponPivot, "rotation:y", 0f, Mathf.Min(0.25f, duration * 0.5f));
    }

    private void Shove()
    {
        if (Grabber != null)
        {
            Grip -= 16f + Stats.Stamina * 0.06f;
            Stats.Stamina = Mathf.Max(0, Stats.Stamina - 5f);
            _cam.Shake(0.3f);
            Main.Instance.Audio.Play(Sfx.Hit);
            if (Grip <= 0) BreakFree();
            return;
        }
        if (_attackCooldown > 0 || Stats.Stamina < 8) return;
        _attackCooldown = 0.5f;
        Stats.Stamina -= 12f;
        SwingAnimation(0.4f);
        foreach (var alien in GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>())
        {
            if (alien.Alive && InArc(alien.GlobalPosition, 1.4f + alien.Radius, 80f))
            {
                alien.TakeDamage(2f, GlobalPosition, 4.5f, melee: true, stun: 0.9f);
                Main.Instance.Audio.Play(Sfx.Hit, alien.GlobalPosition);
            }
        }
    }

    public void Equip(Item item)
    {
        Equipped = item;
        _weaponMesh.Visible = item != null;
        if (item != null)
        {
            var len = item.Def.Range * 0.5f;
            _weaponMesh.Mesh = new BoxMesh { Size = new Vector3(0.07f, 0.07f, len) };
            _weaponMesh.Position = new Vector3(0, 0, -len / 2);
            var color = item.Def.Id switch
            {
                "crowbar" or "pipe" => new Color(0.35f, 0.36f, 0.38f),
                "axe" => new Color(0.7f, 0.15f, 0.12f),
                "knife" => new Color(0.75f, 0.75f, 0.78f),
                _ => new Color(0.55f, 0.4f, 0.25f),
            };
            _weaponMesh.MaterialOverride = Build.Mat(color, 0.5f, 0.4f);
        }
    }

    // ------------------------------------------------------------------ damage & status

    public void TakeDamage(float amount, Alien source, float bleedChance = 0.3f)
    {
        if (Dead) return;
        Stats.Health -= amount;
        Stats.AddPanic(14f);
        if (GD.Randf() < bleedChance && !Stats.Bleeding)
        {
            Stats.Bleeding = true;
            Main.Instance.Hud.Log("You're bleeding!", new Color(1, 0.25f, 0.25f));
        }
        _cam.Shake(0.8f);
        Main.Instance.Hud.FlashDamage();
        Main.Instance.Audio.Play(Sfx.Hurt);
        if (Sleeping) WakeUp("Pain tears you from sleep!");
        if (source != null)
        {
            Velocity += (GlobalPosition - source.GlobalPosition).Flat().Normalized() * 4f;
        }
        CheckDeath(source);
    }

    public void Stun(float seconds)
    {
        StunTimer = Mathf.Max(StunTimer, seconds);
        Stats.AddPanic(12f);
        _cam.Shake(0.5f);
    }

    public void GrabbedBy(Alien alien)
    {
        if (Grabber != null || Dead) return;
        Grabber = alien;
        Grip = 100f;
        Sleeping = false;
        Main.Instance.Clock.SpeedMultiplier = 1f;
        Stats.AddPanic(35f);
        _cam.Shake(1f);
    }

    public void BreakFree()
    {
        if (Grabber == null) return;
        var g = Grabber;
        Grabber = null;
        Main.Instance.Hud.Log("You tear yourself free!", new Color(0.6f, 1f, 0.6f));
        g.ReleaseGrab(stunned: true);
        Velocity = (GlobalPosition - g.GlobalPosition).Flat().Normalized() * 6f;
    }

    public void ReleasedByGrabber()
    {
        Grabber = null;
    }

    private void UpdateGrabbed(float dt)
    {
        if (!IsInstanceValid(Grabber) || !Grabber.Alive)
        {
            Grabber = null;
            return;
        }
        Grip = Mathf.Min(100f, Grip + 7f * dt);
        var hold = Grabber.GlobalPosition + Grabber.ForwardFlat * (Grabber.Radius + 0.45f);
        hold.Y = GlobalPosition.Y;
        Velocity = (hold - GlobalPosition) * 10f;
        MoveAndSlide();
        if (Input.IsActionJustPressed("shove") || Input.IsActionJustPressed("attack")) Shove();
        Stats.AddPanic(6f * dt);
    }

    private void CheckDeath(Alien source = null)
    {
        if (Dead || Stats.Health > 0) return;
        Dead = true;
        Velocity = Vector3.Zero;
        FlashlightOn = false;
        _flashlight.Visible = false;
        var t = CreateTween();
        t.TweenProperty(_visual, "rotation:x", -Mathf.Pi / 2f, 0.6f);
        t.Parallel().TweenProperty(_visual, "position:y", 0.25f, 0.6f);
        string reason = source != null ? "Killed by something you never understood."
            : Stats.Bleeding ? "You bled out."
            : Stats.Thirst >= 90 ? "You died of dehydration."
            : Stats.Hunger >= 90 ? "You starved."
            : "You died.";
        Main.Instance.GameOver(reason);
    }

    public void Abducted()
    {
        if (Dead) return;
        Dead = true;
        Grabber = null;
        Visible = false;
        Main.Instance.GameOver("You were taken. Nobody ever found out where.");
    }

    // ------------------------------------------------------------------ sleep

    private void TrySleep()
    {
        if (Sleeping) { WakeUp("You force yourself awake."); return; }
        if (Stats.Fatigue < 30) { Main.Instance.Hud.Log("You're not tired enough to sleep."); return; }
        if (Stats.Panic > 30) { Main.Instance.Hud.Log("You're far too scared to sleep.", new Color(0.8f, 0.6f, 1f)); return; }
        if (NearestAlienDistance() < 16f) { Main.Instance.Hud.Log("You can't sleep. You feel watched.", new Color(0.8f, 0.6f, 1f)); return; }
        Sleeping = true;
        FlashlightOn = false;
        Main.Instance.Clock.SpeedMultiplier = 30f;
        Main.Instance.Hud.Log("You close your eyes...");
    }

    public void WakeUp(string message)
    {
        if (!Sleeping) return;
        Sleeping = false;
        Main.Instance.Clock.SpeedMultiplier = 1f;
        Main.Instance.Hud.Log(message, new Color(0.9f, 0.85f, 0.6f));
    }

    private void SleepChecks(float dt)
    {
        _senseTimer -= dt;
        if (_senseTimer > 0) return;
        _senseTimer = 0.25f;
        if (Stats.Fatigue <= 1f) WakeUp("You wake up feeling rested.");
        else if (Stats.Hunger > 85 || Stats.Thirst > 85) WakeUp("Hunger and thirst wake you.");
        else if (NearestAlienDistance() < 13f)
        {
            Stats.AddPanic(30f);
            WakeUp("You jolt awake. Something is very close.");
        }
    }

    public float NearestAlienDistance()
    {
        float best = float.MaxValue;
        foreach (var a in GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>())
            if (a.Alive && !a.IsDecoy) best = Mathf.Min(best, a.GlobalPosition.DistanceTo(GlobalPosition));
        return best;
    }

    // ------------------------------------------------------------------ items

    public void UseItem(Item item)
    {
        if (Dead || !Inventory.Items.Contains(item)) return;
        var def = item.Def;
        var hud = Main.Instance.Hud;
        switch (def.Kind)
        {
            case ItemKind.Food:
            case ItemKind.Drink:
            case ItemKind.Medical:
                Stats.Hunger = Mathf.Clamp(Stats.Hunger + def.Hunger, 0, 100);
                Stats.Thirst = Mathf.Clamp(Stats.Thirst + def.Thirst, 0, 100);
                Stats.Fatigue = Mathf.Clamp(Stats.Fatigue + def.Fatigue, 0, 100);
                Stats.Health = Mathf.Clamp(Stats.Health + def.Health, 0, 100);
                Stats.AddPanic(def.Panic);
                if (def.StopsBleeding && Stats.Bleeding)
                {
                    Stats.Bleeding = false;
                    hud.Log("The bleeding stops.", new Color(0.6f, 1f, 0.6f));
                }
                hud.Log($"You {def.UseVerb.ToLower()} the {def.Name.ToLower()}.");
                Inventory.Remove(item);
                NoiseSystem.Emit(GetTree(), GlobalPosition, 2f, NoiseKind.Search, this);
                break;
            case ItemKind.Weapon:
                Equip(Equipped == item ? null : item);
                hud.Log(Equipped == null ? $"You put away the {def.Name.ToLower()}." : $"You grip the {def.Name.ToLower()}.");
                break;
            case ItemKind.Battery:
                Battery = Mathf.Max(Battery, def.Charge);
                Inventory.Remove(item);
                hud.Log(def.Id == "cell" ? "The alien cell clicks into place. The beam turns a faint, unnatural white." : "You load a fresh battery.");
                Main.Instance.Audio.Play(Sfx.Click);
                break;
            case ItemKind.Throwable:
                var from = GlobalPosition + Vector3.Up * 1.4f;
                var to = AimPoint;
                var flat = (to - GlobalPosition).Flat();
                if (flat.Length() > 13f) to = GlobalPosition + flat.Normalized() * 13f;
                ThrownObject.Throw(Main.Instance.WorldRoot, from, to, def.Id == "flare");
                Inventory.Remove(item);
                hud.Log(def.Id == "flare" ? "You strike the flare and toss it. Red light floods the street." : "You wind the alarm clock and throw it. It starts ringing wildly.");
                break;
            case ItemKind.Artifact:
                Inventory.Remove(item);
                Stats.AddPanic(def.Panic);
                Main.Instance.Journal.StudyArtifact();
                break;
        }
    }

    public void DropItem(Item item)
    {
        if (!Inventory.Items.Contains(item)) return;
        if (Equipped == item) Equip(null);
        Inventory.Remove(item);
        var pile = new LootContainer { DisplayName = "Dropped Items" };
        pile.Items.Add(item);
        Main.Instance.WorldRoot.AddChild(pile);
        pile.GlobalPosition = GlobalPosition + Facing * 0.6f;
        Main.Instance.Hud.Log($"You drop the {item.Def.Name.ToLower()}.");
    }

    // ------------------------------------------------------------------ noise rings

    public void ShowNoiseRing(Vector3 position, float radius, bool mine)
    {
        if (position.DistanceTo(GlobalPosition) > 40f) return;
        var ring = _rings[_ringIndex++ % _rings.Length];
        ring.GlobalPosition = new Vector3(position.X, 0.1f, position.Z);
        ring.Scale = Vector3.One * 0.3f;
        ring.Visible = true;
        var mat = (StandardMaterial3D)ring.MaterialOverride;
        var color = mine ? new Color(1f, 1f, 1f, 0.55f) : new Color(1f, 0.35f, 0.35f, 0.55f);
        mat.AlbedoColor = color;
        var t = ring.CreateTween();
        t.TweenProperty(ring, "scale", new Vector3(radius, 1, radius), 0.6f).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(mat, "albedo_color", new Color(color.R, color.G, color.B, 0f), 0.8f);
        t.TweenCallback(Callable.From(() => ring.Visible = false));
    }
}
