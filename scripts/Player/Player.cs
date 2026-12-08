using System.Linq;
using Godot;

namespace FadedLion;

/// <summary>
/// First-person survivor: mouse-look, guns and melee, flashlight, survival stats.
/// </summary>
public partial class Player : CharacterBody3D
{
    public const float WalkSpeed = 3.2f;
    public const float SprintSpeed = 5.6f;
    public const float SneakSpeed = 1.6f;
    public const float EyeHeight = 1.6f;
    public const float CrouchEyeHeight = 1.05f;
    public const float FlashlightHalfAngle = 22f;
    public const float FlashlightRange = 22f;
    public const float BaseFov = 75f;
    public const float MouseSensitivity = 0.0024f;

    public readonly SurvivalStats Stats = new();
    public readonly Inventory Inventory = new();
    public Item Equipped { get; private set; }
    public bool FlashlightOn { get; private set; }
    public float Battery { get; private set; } = 70f;
    public bool Sneaking { get; private set; }
    public bool Sprinting { get; private set; }
    public bool Sleeping { get; private set; }
    public bool Aiming { get; private set; }
    public bool Dead { get; private set; }
    public Alien Grabber { get; private set; }
    public float Grip { get; private set; }
    public float StunTimer { get; private set; }
    public float ReloadProgress => _reloadTimer > 0 ? 1f - _reloadTimer / Mathf.Max(0.01f, Equipped?.Def.ReloadTime ?? 1f) : 0f;
    public bool Reloading => _reloadTimer > 0;
    /// <summary>Current weapon spread in degrees (drives the crosshair).</summary>
    public float CurrentSpread { get; private set; }
    public IInteractable Focus { get; private set; }
    public Camera3D Camera { get; private set; }
    public bool IsMoving => Velocity.Flat().Length() > 0.3f;

    /// <summary>Horizontal facing direction (used by AI: "is the player looking at me?").</summary>
    public Vector3 Facing => (-GlobalTransform.Basis.Z).Flat().Normalized();
    public Vector3 LookDirection => -Camera.GlobalTransform.Basis.Z;
    public Vector3 EyePosition => Camera.GlobalPosition;
    public float HeadingDegrees => Mathf.PosMod(Mathf.RadToDeg(-Rotation.Y), 360f);

    private Node3D _head;
    private Node3D _viewmodel;
    private Node3D _weaponModel;
    private SpotLight3D _flashlight;
    private OmniLight3D _muzzleFlash;
    private float _pitch;
    private float _attackCooldown;
    private float _reloadTimer;
    private float _stepTimer;
    private float _senseTimer;
    private float _bob;
    private float _shake;
    private float _recoilKick;
    private float _empFlicker;
    private float _eyeHeight = EyeHeight;
    private Vector3 _viewmodelRest = new(0.26f, -0.24f, -0.45f);

    public override void _Ready()
    {
        CollisionLayer = Layers.Player;
        CollisionMask = Layers.World | Layers.Door | Layers.Alien;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.32f, Height = 1.75f }, Position = new Vector3(0, 0.875f, 0) });

        // Body is only drawn as a shadow.
        var body = Build.Mesh(this, new CapsuleMesh { Radius = 0.28f, Height = 1.75f }, new Vector3(0, 0.875f, 0), Build.Mat(new Color(0.4f, 0.35f, 0.3f)));
        body.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;

        _head = new Node3D { Position = new Vector3(0, EyeHeight, 0) };
        AddChild(_head);
        Camera = new Camera3D { Fov = BaseFov, Near = 0.05f, Far = 220f, Current = true };
        _head.AddChild(Camera);

        _viewmodel = new Node3D { Position = _viewmodelRest };
        Camera.AddChild(_viewmodel);

        _flashlight = new SpotLight3D
        {
            Position = new Vector3(-0.15f, -0.12f, -0.1f),
            SpotRange = FlashlightRange,
            SpotAngle = FlashlightHalfAngle + 4,
            SpotAttenuation = 0.8f,
            LightEnergy = 4f,
            LightColor = new Color(1f, 0.95f, 0.82f),
            ShadowEnabled = true,
            Visible = false,
        };
        Camera.AddChild(_flashlight);

        _muzzleFlash = new OmniLight3D { LightColor = new Color(1f, 0.75f, 0.4f), OmniRange = 9f, LightEnergy = 0f, Position = new Vector3(0.25f, -0.15f, -1.0f) };
        Camera.AddChild(_muzzleFlash);

        // Starting kit: whatever you grabbed on the way out.
        var pistol = ItemDb.Create("pistol");
        pistol.Loaded = 8;
        Inventory.Add(pistol);
        Inventory.Add(ItemDb.Create("radio"));
        Inventory.Add(ItemDb.Create("water"));
        Inventory.Add(ItemDb.Create("chocolate"));
        Equip(pistol);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Dead || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        if (e is InputEventMouseMotion motion && !Sleeping)
        {
            float sens = MouseSensitivity * (Aiming ? Camera.Fov / BaseFov : 1f);
            RotateY(-motion.Relative.X * sens);
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * sens, Mathf.DegToRad(-85), Mathf.DegToRad(85));
        }
    }

    // ------------------------------------------------------------------ main loop

    public override void _PhysicsProcess(double delta)
    {
        if (Dead) return;
        float dt = (float)delta;
        var clock = Main.Instance.Clock;

        _attackCooldown -= dt;
        StunTimer = Mathf.Max(0, StunTimer - dt);
        UpdateCamera(dt);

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

        bool controls = Input.MouseMode == Input.MouseModeEnum.Captured;

        // Movement
        var input = controls ? Input.GetVector("move_left", "move_right", "move_forward", "move_back") : Vector2.Zero;
        var dir = (GlobalTransform.Basis * new Vector3(input.X, 0, input.Y)).Flat();
        if (dir.LengthSquared() > 1) dir = dir.Normalized();
        Aiming = controls && Input.IsActionPressed("aim") && !Reloading;
        bool wantsSprint = controls && Input.IsActionPressed("sprint") && input.Y < -0.1f && !Sneaking && !Aiming;
        Sprinting = wantsSprint && Stats.Stamina > 1f;

        float speed = Sneaking ? SneakSpeed : Sprinting ? SprintSpeed : WalkSpeed;
        if (Aiming) speed *= 0.6f;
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

        if (IsMoving)
        {
            _bob += dt * (Sprinting ? 14f : Sneaking ? 6f : 9f);
            _stepTimer -= dt;
            if (_stepTimer <= 0)
            {
                _stepTimer = Sprinting ? 0.32f : Sneaking ? 0.7f : 0.48f;
                float radius = Sprinting ? 15f : Sneaking ? 2.2f : 7f;
                NoiseSystem.Emit(GetTree(), GlobalPosition, radius, Sneaking ? NoiseKind.SneakStep : NoiseKind.Footstep, this);
            }
        }

        Stats.Tick(clock.LastDeltaMinutes, dt, Sprinting, false);
        UpdateReload(dt);
        UpdateSpread();
        UpdateFlashlight(dt);
        UpdateDarknessPanic(dt);
        UpdateFocus();
        if (controls) HandleActions();
        CheckDeath();
    }

    private void UpdateCamera(float dt)
    {
        _eyeHeight = Mathf.MoveToward(_eyeHeight, Sneaking ? CrouchEyeHeight : EyeHeight, 3f * dt);
        float bobY = IsMoving && !Sleeping ? Mathf.Sin(_bob) * (Sprinting ? 0.06f : 0.03f) : 0f;
        float bobX = IsMoving && !Sleeping ? Mathf.Cos(_bob * 0.5f) * 0.02f : 0f;
        _head.Position = new Vector3(0, _eyeHeight + bobY, 0);

        // Recoil recovers; panic adds a tremble.
        _recoilKick = Mathf.MoveToward(_recoilKick, 0f, dt * 8f);
        _shake = Mathf.Max(0, _shake - dt * 2.5f);
        float tremble = Stats.PanicNormalized > 0.5f ? (Stats.PanicNormalized - 0.5f) * 0.01f : 0f;
        var shake = new Vector3((float)GD.RandRange(-1, 1), (float)GD.RandRange(-1, 1), 0) * (_shake * 0.04f + tremble);
        _head.Rotation = new Vector3(_pitch + shake.X, shake.Y, Grabber != null ? Mathf.Sin(Time.GetTicksMsec() * 0.02f) * 0.08f : 0f);

        float fov = Aiming && Equipped?.Def.Kind == ItemKind.Gun ? Equipped.Def.AimFov : BaseFov;
        if (Sprinting) fov += 6f;
        Camera.Fov = Mathf.Lerp(Camera.Fov, fov, 1f - Mathf.Exp(-12f * dt));

        var restPos = Aiming ? new Vector3(0f, -0.17f, -0.35f) : _viewmodelRest;
        var sway = new Vector3(bobX, bobY * 0.5f, _recoilKick * 0.08f);
        if (Sprinting) restPos += new Vector3(-0.05f, -0.08f, 0.05f);
        if (Reloading) restPos += new Vector3(0, -0.15f, 0);
        _viewmodel.Position = _viewmodel.Position.Lerp(restPos + sway, 1f - Mathf.Exp(-14f * dt));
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
        if (Input.IsActionJustPressed("reload")) StartReload();

        if (Equipped?.Def.Kind == ItemKind.Gun)
        {
            bool trigger = Equipped.Def.Automatic ? Input.IsActionPressed("attack") : Input.IsActionJustPressed("attack");
            if (trigger) FireGun();
        }
        else if (Input.IsActionPressed("attack")) Melee();
    }

    // ------------------------------------------------------------------ perception

    /// <summary>Is this point on screen (inside the camera frustum)?</summary>
    public bool InView(Vector3 point) => Camera.IsPositionInFrustum(point);

    /// <summary>
    /// Can the player currently see this point? It must be on screen, in line of sight and close enough for the light.
    /// Anything within arm's reach is felt, even behind you.
    /// </summary>
    public bool CanSee(Vector3 point, out bool viaFlashlight)
    {
        viaFlashlight = false;
        var eye = EyePosition;
        float dist = eye.DistanceTo(point);
        var exclude = new Godot.Collections.Array<Rid> { GetRid() };
        if (dist < 2.2f) return Build.LineOfSight(this, eye, point, exclude);
        if (!InView(point)) return false;

        float range = Mathf.Lerp(9f, 60f, Main.Instance.Clock.Daylight);
        if (InFlashlightCone(point))
        {
            range = Mathf.Max(range, FlashlightRange + 2f);
            viaFlashlight = true;
        }
        if (dist > range) return false;
        return Build.LineOfSight(this, eye, point, exclude);
    }

    private bool InFlashlightCone(Vector3 point)
    {
        if (!FlashlightOn || Battery <= 0) return false;
        var to = point - EyePosition;
        return to.Length() <= FlashlightRange && Mathf.RadToDeg(LookDirection.AngleTo(to.Normalized())) <= FlashlightHalfAngle;
    }

    /// <summary>Is this point lit by the flashlight beam (with line of sight)?</summary>
    public bool InFlashlightBeam(Vector3 point)
    {
        if (Dead || !InFlashlightCone(point)) return false;
        return Build.LineOfSight(this, EyePosition, point, new Godot.Collections.Array<Rid> { GetRid() });
    }

    private void UpdateDarknessPanic(float dt)
    {
        if (Main.Instance.Clock.Daylight < 0.25f && !(FlashlightOn && Battery > 0) && Stats.Panic < 35f)
            Stats.AddPanic(3.2f * dt);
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
        float flicker = Battery < 15 && GD.Randf() < 0.08f ? 0.2f : 1f;
        _flashlight.Visible = FlashlightOn;
        _flashlight.LightEnergy = 4f * flicker * (_empFlicker > 0 && GD.Randf() < 0.5f ? 0.1f : 1f);
        _empFlicker = Mathf.Max(0, _empFlicker - dt);
        _muzzleFlash.LightEnergy = Mathf.MoveToward(_muzzleFlash.LightEnergy, 0f, dt * 80f);
    }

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
        float bestAngle = 28f;
        var eye = EyePosition;
        var look = LookDirection;
        foreach (var node in GetTree().GetNodesInGroup(Groups.Interactable))
        {
            if (node is not IInteractable it || !it.CanInteract) continue;
            var to = it.InteractPosition - eye;
            if (to.Flat().Length() > 2.4f) continue;
            float angle = Mathf.RadToDeg(look.AngleTo(to.Normalized()));
            if (angle < bestAngle) { bestAngle = angle; best = it; }
        }
        Focus = best;
    }

    // ------------------------------------------------------------------ guns

    private void UpdateSpread()
    {
        if (Equipped?.Def.Kind != ItemKind.Gun) { CurrentSpread = 0; return; }
        float s = Equipped.Def.Spread;
        if (Aiming) s *= 0.3f;
        if (IsMoving) s *= Sprinting ? 3f : 1.6f;
        if (Sneaking && !IsMoving) s *= 0.8f;
        s *= 1f + Stats.PanicNormalized * 1.5f; // shaking hands
        s += _recoilKick * 1.2f;
        CurrentSpread = s;
    }

    /// <summary>Turns body and head to look at a point (used by the self-test).</summary>
    public void AimAt(Vector3 point)
    {
        var flat = new Vector3(point.X, GlobalPosition.Y, point.Z);
        if (flat.DistanceTo(GlobalPosition) > 0.01f) LookAt(flat, Vector3.Up);
        var d = point - EyePosition;
        _pitch = Mathf.Atan2(d.Y, new Vector2(d.X, d.Z).Length());
        _head.Rotation = new Vector3(_pitch, 0, 0);
    }

    internal void FireGun()
    {
        var gun = Equipped;
        if (_attackCooldown > 0 || Reloading || Sprinting) return;
        if (gun.Loaded <= 0)
        {
            _attackCooldown = 0.3f;
            Main.Instance.Audio.Play(Sfx.Empty);
            if (Inventory.Rounds(gun.Def.AmmoId) > 0) StartReload();
            else Main.Instance.Hud.Log($"Empty. No {ItemDb.All[gun.Def.AmmoId].Name.ToLower()} left.", new Color(1f, 0.6f, 0.4f));
            return;
        }
        gun.Loaded--;
        _attackCooldown = gun.Def.FireInterval;

        var space = GetWorld3D().DirectSpaceState;
        var origin = EyePosition;
        var exclude = new Godot.Collections.Array<Rid> { GetRid() };
        bool hitSomething = false;
        for (int i = 0; i < gun.Def.Pellets; i++)
        {
            var dir = Scatter(LookDirection, CurrentSpread);
            var query = PhysicsRayQueryParameters3D.Create(origin, origin + dir * 150f, Layers.Sight | Layers.Alien, exclude);
            var hit = space.IntersectRay(query);
            if (hit.Count == 0) continue;
            var point = (Vector3)hit["position"];
            if (hit["collider"].AsGodotObject() is Alien alien && alien.Alive)
            {
                bool weakSpot = point.Y > alien.GlobalPosition.Y + alien.Species.Height * 0.72f;
                float dmg = gun.Def.Damage * (weakSpot ? 1.8f : 1f);
                alien.TakeDamage(dmg, origin, gun.Def.Pellets > 1 ? 0.6f : 1.2f, melee: false);
                Main.Instance.Hud.HitMarker(weakSpot);
                hitSomething = true;
            }
            else ImpactSpark(point);
        }
        if (hitSomething) Main.Instance.Audio.Play(Sfx.Hit);

        // Kick
        float recoil = Mathf.DegToRad(gun.Def.Recoil) * (Aiming ? 0.7f : 1f);
        _pitch = Mathf.Clamp(_pitch + recoil, Mathf.DegToRad(-85), Mathf.DegToRad(85));
        RotateY((float)GD.RandRange(-0.4, 0.4) * recoil);
        _recoilKick = Mathf.Min(_recoilKick + gun.Def.Recoil * 0.4f, 3f);
        _shake = Mathf.Max(_shake, gun.Def.Recoil * 0.12f);
        _muzzleFlash.LightEnergy = 6f;
        Main.Instance.Audio.Play(gun.Def.Pellets > 1 || gun.Def.Damage > 60 ? Sfx.HeavyShot : Sfx.Gunshot);

        // Every shot is a beacon.
        NoiseSystem.Emit(GetTree(), GlobalPosition, gun.Def.NoiseRadius, NoiseKind.Gunshot, this);
        if (gun.Loaded == 0) Main.Instance.Hud.Log("Magazine empty. [R] to reload.", new Color(1f, 0.8f, 0.5f));
    }

    private static Vector3 Scatter(Vector3 dir, float spreadDeg)
    {
        if (spreadDeg <= 0.01f) return dir;
        var right = dir.Cross(Vector3.Up).Normalized();
        if (right.LengthSquared() < 0.01f) right = Vector3.Right;
        var up = right.Cross(dir).Normalized();
        float r = Mathf.DegToRad(spreadDeg) * Mathf.Sqrt(GD.Randf());
        float a = GD.Randf() * Mathf.Tau;
        return (dir + right * Mathf.Cos(a) * r + up * Mathf.Sin(a) * r).Normalized();
    }

    private void ImpactSpark(Vector3 at)
    {
        var spark = Build.Mesh(Main.Instance.WorldRoot, new SphereMesh { Radius = 0.04f, Height = 0.08f }, at, Build.Glow(new Color(1f, 0.8f, 0.4f), 4f), false);
        var t = spark.CreateTween();
        t.TweenProperty(spark, "scale", Vector3.One * 0.1f, 0.25f);
        t.TweenCallback(Callable.From(spark.QueueFree));
    }

    public void StartReload()
    {
        var gun = Equipped;
        if (gun?.Def.Kind != ItemKind.Gun || Reloading || gun.Loaded >= gun.Def.MagSize) return;
        if (Inventory.Rounds(gun.Def.AmmoId) <= 0)
        {
            Main.Instance.Hud.Log($"No {ItemDb.All[gun.Def.AmmoId].Name.ToLower()} for the {gun.Def.Name.ToLower()}.", new Color(1f, 0.6f, 0.4f));
            return;
        }
        _reloadTimer = gun.Def.ReloadTime;
        Main.Instance.Audio.Play(Sfx.Reload);
        NoiseSystem.Emit(GetTree(), GlobalPosition, 3f, NoiseKind.Search, this);
    }

    private void UpdateReload(float dt)
    {
        if (_reloadTimer <= 0) return;
        if (Equipped?.Def.Kind != ItemKind.Gun || Sprinting) { _reloadTimer = 0; return; }
        _reloadTimer -= dt;
        if (_reloadTimer > 0) return;
        var gun = Equipped;
        gun.Loaded += Inventory.TakeRounds(gun.Def.AmmoId, gun.Def.MagSize - gun.Loaded);
        Main.Instance.Audio.Play(Sfx.Click);
    }

    // ------------------------------------------------------------------ melee

    private void Melee()
    {
        if (_attackCooldown > 0) return;
        float damage = 7f, range = 1.3f, cooldown = 0.55f, stamina = 6f, knockback = 1.5f;
        if (Equipped?.Def.Kind == ItemKind.Weapon)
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

        float missChance = Stats.PanicNormalized * 0.4f + (Stats.Fatigue > 80 ? 0.1f : 0f);
        var targets = GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>()
            .Where(a => a.Alive && InArc(a.GlobalPosition, range + a.Radius, 50f))
            .OrderBy(a => a.GlobalPosition.DistanceTo(GlobalPosition))
            .Take(Equipped?.Def.Id == "axe" ? 2 : 1)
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
            Main.Instance.Hud.HitMarker(false);
            Shake(0.4f);
        }
        if (Equipped?.Def.Kind == ItemKind.Weapon)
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
        if (_weaponModel == null) return;
        _weaponModel.Rotation = new Vector3(0.6f, 0.9f, 0);
        var t = CreateTween();
        t.TweenProperty(_weaponModel, "rotation", new Vector3(-0.5f, -0.9f, 0), Mathf.Min(0.15f, duration * 0.4f));
        t.TweenProperty(_weaponModel, "rotation", Vector3.Zero, Mathf.Min(0.25f, duration * 0.5f));
    }

    private void Shove()
    {
        if (Grabber != null)
        {
            Grip -= 16f + Stats.Stamina * 0.06f;
            Stats.Stamina = Mathf.Max(0, Stats.Stamina - 5f);
            Shake(0.3f);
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
            if (alien.Alive && InArc(alien.GlobalPosition, 1.4f + alien.Radius, 70f))
            {
                alien.TakeDamage(2f, GlobalPosition, 4.5f, melee: true, stun: 0.9f);
                Main.Instance.Audio.Play(Sfx.Hit, alien.GlobalPosition);
            }
        }
    }

    public void Equip(Item item)
    {
        Equipped = item;
        _reloadTimer = 0;
        _weaponModel?.QueueFree();
        _weaponModel = null;
        if (item == null) return;

        _weaponModel = new Node3D();
        _viewmodel.AddChild(_weaponModel);
        var metal = Build.Mat(new Color(0.12f, 0.12f, 0.13f), 0.4f, 0.6f);
        var wood = Build.Mat(new Color(0.4f, 0.27f, 0.15f));
        switch (item.Def.Id)
        {
            case "pistol":
                Build.Box(_weaponModel, new Vector3(0.04f, 0.05f, 0.2f), new Vector3(0, 0, -0.05f), metal, false);
                Build.Box(_weaponModel, new Vector3(0.035f, 0.11f, 0.05f), new Vector3(0, -0.07f, 0.03f), metal, false).RotationDegrees = new Vector3(-15, 0, 0);
                break;
            case "shotgun":
                Build.Box(_weaponModel, new Vector3(0.05f, 0.06f, 0.75f), new Vector3(0, 0, -0.3f), metal, false);
                Build.Box(_weaponModel, new Vector3(0.055f, 0.05f, 0.22f), new Vector3(0, -0.05f, -0.4f), wood, false);
                Build.Box(_weaponModel, new Vector3(0.05f, 0.09f, 0.3f), new Vector3(0, -0.04f, 0.15f), wood, false);
                break;
            case "rifle":
                Build.Box(_weaponModel, new Vector3(0.045f, 0.05f, 0.85f), new Vector3(0, 0, -0.35f), metal, false);
                Build.Box(_weaponModel, new Vector3(0.05f, 0.08f, 0.6f), new Vector3(0, -0.05f, -0.05f), wood, false);
                Build.Mesh(_weaponModel, new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.3f }, new Vector3(0, 0.06f, -0.15f), metal, false).RotationDegrees = new Vector3(90, 0, 0);
                break;
            case "carbine":
                Build.Box(_weaponModel, new Vector3(0.05f, 0.07f, 0.65f), new Vector3(0, 0, -0.25f), metal, false);
                Build.Box(_weaponModel, new Vector3(0.035f, 0.14f, 0.05f), new Vector3(0, -0.1f, -0.15f), metal, false);
                Build.Box(_weaponModel, new Vector3(0.04f, 0.08f, 0.2f), new Vector3(0, -0.03f, 0.15f), metal, false);
                break;
            default:
            {
                float len = item.Def.Range * 0.45f;
                var color = item.Def.Id switch
                {
                    "crowbar" or "pipe" => new Color(0.35f, 0.36f, 0.38f),
                    "axe" => new Color(0.7f, 0.15f, 0.12f),
                    "knife" => new Color(0.75f, 0.75f, 0.78f),
                    _ => new Color(0.55f, 0.4f, 0.25f),
                };
                Build.Box(_weaponModel, new Vector3(0.05f, 0.05f, len), new Vector3(0.05f, 0.05f, -len / 2f), Build.Mat(color, 0.5f, 0.4f), false)
                    .RotationDegrees = new Vector3(25, 0, 0);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ damage & status

    public void TakeDamage(float amount, Alien source, float bleedChance = 0.3f, bool burn = false)
    {
        if (Dead) return;
        Stats.Health -= amount;
        Stats.AddPanic(14f);
        if (GD.Randf() < bleedChance && !Stats.Bleeding)
        {
            Stats.Bleeding = true;
            Main.Instance.Hud.Log("You're bleeding!", new Color(1, 0.25f, 0.25f));
        }
        if (burn)
        {
            if (Stats.BurnTimer <= 0) Main.Instance.Hud.Log("Your skin is burning! Burn gel or a first aid kit will help.", new Color(1f, 0.55f, 0.2f));
            Stats.BurnTimer = Mathf.Max(Stats.BurnTimer, 25f);
        }
        Shake(0.8f);
        Main.Instance.Hud.FlashDamage();
        Main.Instance.Audio.Play(Sfx.Hurt);
        if (Sleeping) WakeUp("Pain tears you from sleep!");
        if (source != null && IsInstanceValid(source))
            Velocity += (GlobalPosition - source.GlobalPosition).Flat().Normalized() * 3f;
        CheckDeath(source);
    }

    public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

    public void Stun(float seconds)
    {
        StunTimer = Mathf.Max(StunTimer, seconds);
        Stats.AddPanic(12f);
        Shake(0.5f);
    }

    public void GrabbedBy(Alien alien)
    {
        if (Grabber != null || Dead) return;
        Grabber = alien;
        Grip = 100f;
        Sleeping = false;
        _reloadTimer = 0;
        Main.Instance.Clock.SpeedMultiplier = 1f;
        Stats.AddPanic(35f);
        Shake(1f);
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

    public void ReleasedByGrabber() => Grabber = null;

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
        // Forced to look at it.
        var toAlien = (Grabber.GlobalPosition - GlobalPosition).Flat();
        if (toAlien.LengthSquared() > 0.01f)
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(-toAlien.X, -toAlien.Z), dt * 4f), 0);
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
        _viewmodel.Visible = false;
        var t = CreateTween();
        t.TweenProperty(_head, "position:y", 0.25f, 0.8f).SetEase(Tween.EaseType.In);
        t.Parallel().TweenProperty(_head, "rotation:z", 1.3f, 0.8f);
        string reason = source != null ? "Killed by something you never understood."
            : Stats.BurnTimer > 0 ? "The burns were too much."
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
        _viewmodel.Visible = false;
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
                if (def.TreatsBurns && Stats.BurnTimer > 0)
                {
                    Stats.BurnTimer = 0;
                    hud.Log("The burning eases.", new Color(0.6f, 1f, 0.6f));
                }
                hud.Log($"You {def.UseVerb.ToLower()} the {def.Name.ToLower()}.");
                Inventory.Remove(item);
                NoiseSystem.Emit(GetTree(), GlobalPosition, 2f, NoiseKind.Search, this);
                break;
            case ItemKind.Weapon:
            case ItemKind.Gun:
                Equip(Equipped == item ? null : item);
                hud.Log(Equipped == null ? $"You put away the {def.Name.ToLower()}." : $"You ready the {def.Name.ToLower()}.");
                break;
            case ItemKind.Ammo:
                if (Equipped?.Def.Kind == ItemKind.Gun && Equipped.Def.AmmoId == def.Id) StartReload();
                else hud.Log($"Nothing equipped takes {def.Name.ToLower()}.");
                break;
            case ItemKind.Battery:
                Battery = Mathf.Max(Battery, def.Charge);
                Inventory.Remove(item);
                hud.Log(def.Id == "cell" ? "The alien cell clicks into place. The beam turns a faint, unnatural white." : "You load a fresh battery.");
                Main.Instance.Audio.Play(Sfx.Click);
                break;
            case ItemKind.Throwable:
            {
                var from = EyePosition + LookDirection * 0.5f;
                var query = PhysicsRayQueryParameters3D.Create(EyePosition, EyePosition + LookDirection * 14f, Layers.Sight, new Godot.Collections.Array<Rid> { GetRid() });
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                var to = hit.Count > 0 ? (Vector3)hit["position"] - LookDirection * 0.3f : EyePosition + LookDirection * 14f;
                ThrownObject.Throw(Main.Instance.WorldRoot, from, to, def.Id == "flare");
                Inventory.Remove(item);
                hud.Log(def.Id == "flare" ? "You strike the flare and toss it. Red light floods the street." : "You wind the alarm clock and throw it. It starts ringing wildly.");
                break;
            }
            case ItemKind.Radio:
                Main.Instance.Radio.Tune(this);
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
        if (item == null || !Inventory.Items.Contains(item)) return;
        if (Equipped == item) Equip(null);
        Inventory.Remove(item);
        var pile = new LootContainer { DisplayName = "Dropped Items" };
        pile.Items.Add(item);
        Main.Instance.WorldRoot.AddChild(pile);
        pile.GlobalPosition = GlobalPosition + Facing * 0.6f;
        Main.Instance.Hud.Log($"You drop the {item.Def.Name.ToLower()}.");
    }
}
