using System.Linq;
using Godot;

namespace FadedLion;

public enum AlienState { Dormant, Wander, Investigate, Observe, Stalk, Hunt, Attack, Grab, Flee, Disguised, Stunned, Return }

/// <summary>
/// One visitor. Its behaviour is assembled from the species' traits, so the same code produces
/// a mindless hunter in one run and a silent watcher that only moves when you look away in the next.
/// </summary>
public partial class Alien : CharacterBody3D
{
    public AlienSpecies Species;
    public bool IsDecoy;
    public Vector3 Home;

    public float Health { get; private set; }
    public bool Alive => !_dead;
    public float Radius { get; private set; } = 0.4f;
    public AlienState State { get; private set; } = AlienState.Wander;
    public bool Perceived { get; private set; }
    public Vector3 ForwardFlat => (-GlobalTransform.Basis.Z).Flat().Normalized();

    private AlienVisual _visual;
    private NavigationAgent3D _agent;
    private CollisionShape3D _shape;
    private RandomNumberGenerator _rng;
    private Player _player;

    private bool _dead;
    private float _stateTimer;
    private float _senseTimer;
    private float _attackCooldown;
    private float _windup;
    private bool _seesPlayer;
    private Vector3 _lastKnown;
    private float _timeSinceSeen = 999f;
    private float _timeSinceHit = 999f;
    private Vector3? _moveTarget;
    private float _moveSpeed;
    private Vector3 _agentTarget = new(9999, 0, 9999);
    private float _repathTimer;
    private float _stuckTimer;
    private float _doorTimer;
    private float _blinkCooldown;
    private float _beamCooldown;
    private float _weaponCooldown;
    private float _laserCharge;
    private Vector3 _laserAim;
    private MeshInstance3D _laserBeam;
    private float _strafeTimer;
    private float _strafeSign = 1f;
    private float _shriekCooldown;
    private bool _decoysSpawned;
    private float _observeTime;
    private float _watchedTime;
    private float _aggro;
    private float _beamTime;
    private float _grabTime;
    private float _empTick;
    private float _decoyLife = 45f;
    private float _regenWhileSeen;
    private float _stalkSeenTime;
    private bool _watched;
    private bool _facePlayer;

    public override void _Ready()
    {
        _rng = new RandomNumberGenerator();
        _rng.Randomize();
        AddToGroup(Groups.Aliens);
        CollisionLayer = Layers.Alien;
        CollisionMask = Layers.World | Layers.Door | Layers.Player | Layers.Alien;
        Health = IsDecoy ? 1f : Species.MaxHealth;

        // Kept within the navmesh agent radius (0.5) so they fit through doorways.
        Radius = Species.Plan == BodyPlan.Biped ? 0.3f : 0.4f;
        float height = Mathf.Max(Species.Height, Radius * 2 + 0.1f);
        _shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = Radius, Height = height }, Position = new Vector3(0, height / 2, 0) };
        AddChild(_shape);

        _visual = new AlienVisual();
        AddChild(_visual);
        _visual.Build(Species, _rng);
        _visual.Visible = false;

        _agent = new NavigationAgent3D
        {
            PathDesiredDistance = 0.7f,
            TargetDesiredDistance = 0.9f,
            Radius = Radius,
            AvoidanceEnabled = false,
            PathMaxDistance = 4f,
        };
        AddChild(_agent);

        _blinkCooldown = _rng.RandfRange(4f, 8f);
        _beamCooldown = _rng.RandfRange(3f, 6f);
        _weaponCooldown = _rng.RandfRange(0.8f, 2f);
        if (Species.Has(Trait.Nocturnal) && !IsDecoy && Main.Instance.Clock.Daylight > 0.5f) SetState(AlienState.Dormant);
    }

    // ================================================================== main loop

    public override void _PhysicsProcess(double delta)
    {
        if (_dead) return;
        float dt = (float)delta;
        _player = Main.Instance.Player;
        if (_player == null) return;

        _stateTimer -= dt;
        _attackCooldown -= dt;
        _blinkCooldown -= dt;
        _beamCooldown -= dt;
        _weaponCooldown -= dt;
        _strafeTimer -= dt;
        _shriekCooldown -= dt;
        _timeSinceSeen += dt;
        _timeSinceHit += dt;
        _moveTarget = null;
        _facePlayer = false;

        if (IsDecoy)
        {
            _decoyLife -= dt;
            if (_decoyLife <= 0) { Dissolve(false); return; }
        }

        UpdatePerception(dt);

        _senseTimer -= dt;
        if (_senseTimer <= 0)
        {
            _senseTimer = 0.2f;
            bool saw = _seesPlayer;
            _seesPlayer = CanSeePlayer();
            if (_seesPlayer)
            {
                _lastKnown = _player.GlobalPosition;
                _timeSinceSeen = 0;
                if (!saw) OnSpotPlayer();
            }
            SenseLight();
        }

        PassiveTraits(dt);
        RunState(dt);

        // Some of them cannot move while you are looking at them.
        bool frozen = Species.Has(Trait.FreezesWhenWatched) && _watched && State is not (AlienState.Dormant or AlienState.Disguised or AlienState.Grab);
        _visual.Frozen = frozen;
        if (frozen)
        {
            if (State is AlienState.Hunt or AlienState.Stalk or AlienState.Attack)
            {
                _watchedTime += dt;
                if (_watchedTime > 2.5f) Discover(Trait.FreezesWhenWatched);
            }
            _windup = 0;
            Velocity = new Vector3(0, Velocity.Y, 0);
            MoveAndSlide();
            return;
        }

        Move(dt);
    }

    // ================================================================== perception

    private void UpdatePerception(float dt)
    {
        bool viaFlashlight = false;
        var center = GlobalPosition + Vector3.Up * Mathf.Min(Species.Height * 0.6f, 1.4f);
        bool seen = !_player.Dead && !_player.Sleeping && _player.CanSee(center, out viaFlashlight);
        Perceived = seen || State == AlienState.Disguised;

        // "Watched" = actually in front of the player's eyes, not just sensed nearby.
        var toMe = (GlobalPosition - _player.GlobalPosition).Flat();
        _watched = seen && _player.InView(center);

        // First person: the renderer decides what you can see; they are always in the world.
        _visual.Visible = true;
        _visual.SetDisguised(State == AlienState.Disguised);

        // Cloaked: barely a shimmer until close, lit up or recently struck.
        if (Species.Has(Trait.Cloaking) && State != AlienState.Disguised)
        {
            float dist = toMe.Length();
            bool exposed = dist < 3f || _timeSinceHit < 2f || State == AlienState.Attack || State == AlienState.Grab;
            _visual.SetAlpha(exposed ? 1f : 0.07f + Mathf.Abs(Mathf.Sin(Time.GetTicksMsec() * 0.004f)) * 0.06f);
            if (exposed && seen && dist < 3f) Discover(Trait.Cloaking);
        }

        if (seen && State != AlienState.Disguised)
        {
            Main.Instance.Journal.OnSighting(this);
            if (State != AlienState.Dormant)
            {
                float d = Mathf.Min(toMe.Length(), 20f);
                _player.Stats.AddPanic(dt * (3f + 16f * (1f - d / 20f)));
            }
            else if (Species.Has(Trait.Nocturnal)) Discover(Trait.Nocturnal);
        }
    }

    private bool CanSeePlayer()
    {
        if (_player.Dead) return false;
        var target = _player.GlobalPosition + Vector3.Up * 1.1f;
        var eye = GlobalPosition + Vector3.Up * Mathf.Max(0.6f, Species.Height * 0.85f);
        float dist = (target - eye).Flat().Length();

        if (State == AlienState.Dormant) return dist < 2.5f;
        if (State == AlienState.Disguised) return dist < 2.8f;

        float range = Species.SightRange * Mathf.Lerp(0.8f, 1f, Main.Instance.Clock.Daylight);
        if (_player.FlashlightOn) range *= Species.Has(Trait.LightAttracted) ? 2.2f : 1.4f;
        if (_player.Sneaking) range *= 0.6f;

        if (Species.Has(Trait.ThermalSight) && dist < 12f) return true;
        if (dist > range) return false;

        bool alert = State is AlienState.Hunt or AlienState.Attack or AlienState.Stalk or AlienState.Observe;
        if (!alert && dist > 2f)
        {
            float angle = Mathf.RadToDeg(ForwardFlat.AngleTo((target - eye).Flat().Normalized()));
            if (angle > 75f) return false;
        }
        if (Species.Has(Trait.MotionSight) && !_player.IsMoving && dist > 1.6f)
        {
            if (_seesPlayer && Perceived) Discover(Trait.MotionSight); // it was looking at you, and lost you
            return false;
        }
        return Build.LineOfSight(this, eye, target, new Godot.Collections.Array<Rid> { GetRid(), _player.GetRid() });
    }

    public void HearNoise(Vector3 position, float radius, NoiseKind kind)
    {
        if (_dead) return;
        float dist = position.DistanceTo(GlobalPosition);
        float effective = radius * Species.HearingMultiplier;

        if (kind == NoiseKind.Alarm && Species.Has(Trait.WeakToSound) && dist < 9f && !IsDecoy)
        {
            Stun(2.2f);
            ApplyDamage(6f);
            if (_player.GlobalPosition.DistanceTo(GlobalPosition) < 25f) Discover(Trait.WeakToSound);
            return;
        }
        if (dist > effective) return;
        if (State == AlienState.Dormant && dist > Mathf.Min(effective * 0.4f, 5f)) return;
        if (State == AlienState.Disguised && dist > 3f) return;
        if (State is AlienState.Grab or AlienState.Attack or AlienState.Stunned) return;

        if (Species.Has(Trait.KeenHearing) && kind == NoiseKind.SneakStep && _player.GlobalPosition.DistanceTo(GlobalPosition) < 15f)
            Discover(Trait.KeenHearing);

        if (State is AlienState.Hunt or AlienState.Stalk or AlienState.Observe)
        {
            if (!_seesPlayer) _lastKnown = position;
            return;
        }
        if (Species.Has(Trait.Territorial) && position.DistanceTo(Home) > 24f) return;
        Investigate(position);
    }

    /// <summary>Another of them screamed. Come.</summary>
    public void AnswerCall(Vector3 playerPosition)
    {
        if (_dead || State is AlienState.Grab or AlienState.Attack or AlienState.Stunned || IsDecoy) return;
        _lastKnown = playerPosition;
        _timeSinceSeen = 0;
        SetState(AlienState.Hunt);
    }

    private void OnSpotPlayer()
    {
        if (State is AlienState.Attack or AlienState.Grab or AlienState.Stunned or AlienState.Flee) return;

        if (State == AlienState.Disguised)
        {
            Reveal();
            return;
        }
        if (State == AlienState.Dormant)
        {
            Main.Instance.Hud.Log("It stirs.", new Color(1f, 0.5f, 0.5f));
        }

        if (Species.Has(Trait.Decoys) && !_decoysSpawned && !IsDecoy)
        {
            _decoysSpawned = true;
            for (int i = 0; i < 2; i++)
                Main.Instance.Director.SpawnAlien(GlobalPosition + new Vector3(_rng.RandfRange(-3, 3), 0, _rng.RandfRange(-3, 3)), decoy: true);
        }

        if (Species.Has(Trait.PackHunter) && _shriekCooldown <= 0 && !IsDecoy)
        {
            _shriekCooldown = 25f;
            Shriek();
        }

        if (Species.Has(Trait.Curious) && _aggro < 1f) SetState(AlienState.Observe);
        else if (Species.Has(Trait.Stalker)) SetState(AlienState.Stalk);
        else if (Species.Has(Trait.Territorial) && _player.GlobalPosition.DistanceTo(Home) > 16f) SetState(AlienState.Observe);
        else SetState(AlienState.Hunt);
    }

    private void Shriek()
    {
        Main.Instance.Audio.Play(Sfx.Shriek, GlobalPosition);
        NoiseSystem.Emit(GetTree(), GlobalPosition, 6f, NoiseKind.Shriek, this);
        foreach (var other in GetTree().GetNodesInGroup(Groups.Aliens).OfType<Alien>())
            if (other != this && other.GlobalPosition.DistanceTo(GlobalPosition) < 40f) other.AnswerCall(_player.GlobalPosition);
        if (_player.GlobalPosition.DistanceTo(GlobalPosition) < 45f)
        {
            _player.Stats.AddPanic(20f);
            Main.Instance.Hud.Log($"A piercing, layered shriek from the {Build.Compass(_player.GlobalPosition, GlobalPosition)}!", new Color(1f, 0.4f, 0.4f));
            Discover(Trait.PackHunter);
        }
    }

    // ================================================================== traits that run every frame

    private void SenseLight()
    {
        if (IsDecoy || State == AlienState.Disguised) { _beamTime = 0; return; }
        var chest = GlobalPosition + Vector3.Up * Mathf.Min(Species.Height * 0.6f, 1.4f);
        bool lit = _player.InFlashlightBeam(chest);
        _beamTime = lit ? _beamTime + 0.2f : 0f;
        if (!lit) return;

        if (Species.Has(Trait.WeakToLight))
        {
            ApplyDamage(2.2f);
            if (_beamTime > 0.6f) Discover(Trait.WeakToLight);
        }
        if (Species.Has(Trait.LightAverse) && State is not (AlienState.Flee or AlienState.Dormant or AlienState.Grab))
        {
            SetState(AlienState.Flee, 2.5f);
            Discover(Trait.LightAverse);
        }
        if (Species.Has(Trait.Curious) && _beamTime > 2f && _aggro < 1f)
        {
            _aggro = 1f;
            Main.Instance.Hud.Log("It doesn't like the light in its face.", new Color(1f, 0.5f, 0.5f));
            SetState(AlienState.Hunt);
        }
        if (Species.Has(Trait.LightAttracted) && State is AlienState.Wander or AlienState.Investigate or AlienState.Dormant)
        {
            _lastKnown = _player.GlobalPosition;
            Investigate(_player.GlobalPosition);
            Discover(Trait.LightAttracted);
        }
    }

    private void PassiveTraits(float dt)
    {
        if (IsDecoy) return;
        float playerDist = GlobalPosition.DistanceTo(_player.GlobalPosition);

        if (Species.Has(Trait.Emp) && State != AlienState.Dormant)
        {
            if (playerDist < 11f && _player.ApplyEmp(7f, dt) && playerDist < 9f) Discover(Trait.Emp);
            _empTick -= dt;
            if (_empTick <= 0)
            {
                _empTick = 0.5f;
                foreach (var lamp in GetTree().GetNodesInGroup(Groups.StreetLights).OfType<StreetLight>())
                    if (lamp.GlobalPosition.DistanceTo(GlobalPosition) < 12f) lamp.Disturb(1f);
            }
        }

        if (Species.Has(Trait.Regenerating) && _timeSinceHit > 4f && Health < Species.MaxHealth)
        {
            float heal = 4f * dt;
            Health = Mathf.Min(Species.MaxHealth, Health + heal);
            if (Perceived) { _regenWhileSeen += heal; if (_regenWhileSeen > 12f) Discover(Trait.Regenerating); }
        }

        // Light-attracted ones are pulled toward flares.
        if (Species.Has(Trait.LightAttracted) && State is AlienState.Wander or AlienState.Investigate or AlienState.Dormant)
        {
            foreach (var flare in GetTree().GetNodesInGroup(Groups.Flares).OfType<Node3D>())
            {
                if (flare.GlobalPosition.DistanceTo(GlobalPosition) < 40f)
                {
                    if (State != AlienState.Investigate || _lastKnown.DistanceTo(flare.GlobalPosition) > 2f) Investigate(flare.GlobalPosition);
                    if (playerDist < 30f && Perceived) Discover(Trait.LightAttracted);
                    break;
                }
            }
        }
    }

    // ================================================================== state machine

    private void SetState(AlienState s, float timer = 0f)
    {
        if (s != AlienState.Hunt) CancelLaser();
        if (State == AlienState.Disguised && s != AlienState.Disguised) _visual.SetDisguised(false);
        State = s;
        _stateTimer = timer;
        _stuckTimer = 0;
        if (s == AlienState.Dormant) _visual.AnimSpeed = 0.05f;
    }

    private void Investigate(Vector3 point)
    {
        SetState(AlienState.Investigate, 20f);
        _lastKnown = point;
    }

    private void RunState(float dt)
    {
        float playerDist = GlobalPosition.DistanceTo(_player.GlobalPosition);
        var clock = Main.Instance.Clock;

        switch (State)
        {
            case AlienState.Dormant:
                if (!Species.Has(Trait.Nocturnal) || clock.Daylight < 0.35f) SetState(AlienState.Wander);
                break;

            case AlienState.Disguised:
                if (_stateTimer <= 0) SetState(AlienState.Wander);
                break;

            case AlienState.Wander:
                if (Species.Has(Trait.Nocturnal) && clock.Daylight > 0.6f && !IsDecoy) { SetState(AlienState.Dormant); break; }
                if (_wanderPoint == null)
                {
                    if (_stateTimer > 0) break; // idling
                    // Mimics sometimes stop and become furniture.
                    if (Species.Has(Trait.Mimic) && !IsDecoy && _rng.Randf() < 0.35f)
                    {
                        SetState(AlienState.Disguised, _rng.RandfRange(40f, 90f));
                        break;
                    }
                    float r = Species.Has(Trait.Territorial) ? 10f : 16f;
                    var center = Species.Has(Trait.Territorial) ? Home : GlobalPosition.Lerp(Home, 0.3f);
                    _wanderPoint = center + new Vector3(_rng.RandfRange(-r, r), 0, _rng.RandfRange(-r, r));
                    _stateTimer = _rng.RandfRange(8f, 14f);
                }
                else if (GlobalPosition.Flat().DistanceTo(_wanderPoint.Value.Flat()) < 1.2f || _stateTimer <= 0)
                {
                    _wanderPoint = null;
                    _stateTimer = _rng.RandfRange(2f, 6f);
                }
                else GoTo(_wanderPoint.Value, Species.WalkSpeed);
                break;

            case AlienState.Investigate:
                if (GlobalPosition.Flat().DistanceTo(_lastKnown.Flat()) > 1.5f && _stateTimer > 4f)
                    GoTo(_lastKnown, Mathf.Lerp(Species.WalkSpeed, Species.RunSpeed, 0.35f));
                else if (_stateTimer > 4f) _stateTimer = 4f; // arrived: look around
                else if (_stateTimer <= 0) SetState(AlienState.Wander);
                else RotateY(dt * 1.2f);
                break;

            case AlienState.Observe:
            {
                _facePlayer = true;
                if (Perceived)
                {
                    _observeTime += dt;
                    if (_observeTime > 6f && Species.Has(Trait.Curious)) Discover(Trait.Curious);
                }
                if (Species.Has(Trait.Territorial) && _player.GlobalPosition.DistanceTo(Home) < 14f) { SetState(AlienState.Hunt); break; }
                if (playerDist < 2.6f) { _aggro += dt; if (_aggro >= 1f) SetState(AlienState.Hunt); }
                if (_observeTime > 30f && Species.Has(Trait.Curious)) { _aggro = 1f; SetState(AlienState.Hunt); break; }
                if (_timeSinceSeen > 7f) { SetState(AlienState.Wander); break; }
                // Keep a respectful distance - drift closer, circling.
                if (playerDist > 8f) GoTo(_lastKnown, Species.WalkSpeed);
                else if (playerDist < 5f) GoTo(GlobalPosition + (GlobalPosition - _player.GlobalPosition).Flat().Normalized() * 3f, Species.WalkSpeed);
                break;
            }

            case AlienState.Stalk:
            {
                _facePlayer = _seesPlayer;
                var away = (GlobalPosition - _player.GlobalPosition).Flat().Normalized();
                bool playerLooking = _player.Facing.Dot(away) > 0.4f;
                if (_timeSinceSeen > 10f) { Investigate(_lastKnown); break; }
                if (Perceived && playerLooking)
                {
                    _stalkSeenTime += dt;
                    if (_stalkSeenTime > 3f) Discover(Trait.Stalker);
                    // Caught: slip back out of sight.
                    GoTo(GlobalPosition + away * 4f, Species.RunSpeed * 0.8f);
                    break;
                }
                if (!playerLooking && playerDist < 11f) { SetState(AlienState.Hunt, 12f); break; } // ambush
                if (playerDist > 10f) GoTo(_lastKnown, playerDist > 18f ? Species.RunSpeed : Species.WalkSpeed * 1.2f);
                break;
            }

            case AlienState.Hunt:
            {
                _facePlayer = _seesPlayer && playerDist < 6f;
                if (Species.Has(Trait.Territorial) && GlobalPosition.DistanceTo(Home) > 24f && !IsDecoy)
                {
                    SetState(AlienState.Return);
                    if (Perceived) Discover(Trait.Territorial);
                    break;
                }
                if (_seesPlayer && playerDist <= Species.AttackRange + Radius && _attackCooldown <= 0 && !_player.Dead)
                {
                    SetState(AlienState.Attack);
                    _windup = 0.45f;
                    break;
                }
                TryBlink(playerDist);
                TryStunBeam(playerDist);
                if (UseWeapon(playerDist, dt)) break; // standing still while a laser charges
                if (_strafeTimer > 0 && _seesPlayer)
                {
                    // Sidestep after firing.
                    var side = (_player.GlobalPosition - GlobalPosition).Flat().Normalized().Cross(Vector3.Up) * _strafeSign;
                    _facePlayer = true;
                    GoTo(GlobalPosition + side * 3f, Species.RunSpeed * 0.8f);
                    break;
                }
                var target = _seesPlayer ? _player.GlobalPosition : _lastKnown;
                if (!_seesPlayer && GlobalPosition.Flat().DistanceTo(_lastKnown.Flat()) < 1.5f) { Investigate(_lastKnown); _stateTimer = 4f; break; }
                if (_timeSinceSeen > 14f) { Investigate(_lastKnown); break; }
                GoTo(target, Species.RunSpeed);
                break;
            }

            case AlienState.Attack:
                _facePlayer = true;
                _windup -= dt;
                _visual.AnimSpeed = 2f;
                if (_windup > 0) break;
                if (playerDist <= Species.AttackRange + Radius + 0.5f && !_player.Dead && _player.Grabber == null)
                    Strike();
                _attackCooldown = Species.AttackCooldown;
                if (State == AlienState.Attack) SetState(AlienState.Hunt);
                break;

            case AlienState.Grab:
            {
                _grabTime += dt;
                if (_player.Grabber != this) { SetState(AlienState.Stunned, 2f); break; }
                var dest = Main.Instance.Director.AbductionPoint;
                GoTo(dest, Species.WalkSpeed * 0.9f);
                if (_grabTime > 9f || GlobalPosition.Flat().DistanceTo(dest.Flat()) < 3f)
                {
                    _player.Abducted();
                    Main.Instance.Audio.Play(Sfx.Blink);
                    Dissolve(false);
                }
                break;
            }

            case AlienState.Flee:
            {
                var away = (GlobalPosition - _player.GlobalPosition).Flat().Normalized();
                GoTo(GlobalPosition + away * 6f, Species.RunSpeed);
                if (_stateTimer <= 0) SetState(_timeSinceSeen < 3f ? AlienState.Stalk : AlienState.Wander);
                break;
            }

            case AlienState.Stunned:
                _visual.AnimSpeed = 0.1f;
                if (_stateTimer <= 0) SetState(_timeSinceSeen < 5f ? AlienState.Hunt : AlienState.Wander);
                break;

            case AlienState.Return:
                GoTo(Home, Species.WalkSpeed * 1.3f);
                if (GlobalPosition.DistanceTo(Home) < 3f) SetState(AlienState.Wander);
                if (_seesPlayer && _player.GlobalPosition.DistanceTo(Home) < 14f) SetState(AlienState.Hunt);
                break;
        }
    }

    private Vector3? _wanderPoint;
    private float _dbgHorizontal, _dbgMoved;

    public string DebugInfo
    {
        get
        {
            var next = _agent.GetNextPathPosition();
            var door = GetTree().GetNodesInGroup(Groups.Doors).OfType<Door>().OrderBy(d => d.InteractPosition.DistanceTo(GlobalPosition)).FirstOrDefault();
            return $"pos={GlobalPosition.Snapped(Vector3.One * 0.1f)} next={next.Snapped(Vector3.One * 0.1f)} target={_agentTarget.Snapped(Vector3.One * 0.1f)} finished={_agent.IsNavigationFinished()} reachable={_agent.IsTargetReachable()} vel={Velocity.Flat().Length():0.0} stuck={_stuckTimer:0.0} h={_dbgHorizontal:0.0} moved={_dbgMoved:0.00} timer={_stateTimer:0.0} door={(door == null ? "-" : $"{door.InteractPosition.DistanceTo(GlobalPosition):0.0}m open={door.IsOpen}")}";
        }
    }

    private void Strike()
    {
        if (IsDecoy)
        {
            Main.Instance.Hud.Log("It lunges - and passes straight through you like smoke.", new Color(0.8f, 0.7f, 1f));
            _player.Stats.AddPanic(15f);
            Discover(Trait.Decoys);
            Dissolve(false);
            return;
        }
        if (Species.Has(Trait.Abductor))
        {
            _grabTime = 0;
            _player.GrabbedBy(this);
            SetState(AlienState.Grab);
            Main.Instance.Hud.Log("IT HAS YOU! Mash SPACE to break free!", new Color(1f, 0.3f, 0.3f));
            Discover(Trait.Abductor);
            return;
        }
        _player.TakeDamage(Species.Damage * _rng.RandfRange(0.8f, 1.2f), this);
        if (_timeSinceSeen < 1f && Species.Has(Trait.Stalker) && _player.Facing.Dot((GlobalPosition - _player.GlobalPosition).Flat().Normalized()) < 0)
            Discover(Trait.Stalker);
    }

    public void ReleaseGrab(bool stunned)
    {
        if (State != AlienState.Grab) return;
        SetState(stunned ? AlienState.Stunned : AlienState.Hunt, 2.5f);
        _attackCooldown = 3f;
    }

    private void TryBlink(float playerDist)
    {
        if (!Species.Has(Trait.Blink) || _blinkCooldown > 0 || playerDist < 7f || playerDist > 30f) return;
        if (Perceived && _rng.Randf() < 0.7f) return; // prefers to do it unseen
        // Reappear just behind the player.
        var desired = _player.GlobalPosition - _player.Facing * _rng.RandfRange(3f, 4.5f) + new Vector3(_rng.RandfRange(-1.5f, 1.5f), 0, _rng.RandfRange(-1.5f, 1.5f));
        var map = GetWorld3D().NavigationMap;
        var point = NavigationServer3D.MapGetClosestPoint(map, desired);
        if (point.DistanceTo(desired) > 1.5f) { _blinkCooldown = 1f; return; }
        _blinkCooldown = _rng.RandfRange(7f, 12f);
        SpawnFlash(GlobalPosition);
        GlobalPosition = point;
        SpawnFlash(point);
        Main.Instance.Audio.Play(Sfx.Blink, point);
        _player.Stats.AddPanic(10f);
        if (_player.GlobalPosition.DistanceTo(point) < 8f) Discover(Trait.Blink);
    }

    private Vector3 EyePosition => GlobalPosition + Vector3.Up * Mathf.Clamp(Species.Height * 0.8f, 0.7f, 2.4f) + ForwardFlat * (Radius + 0.15f);
    private Vector3 PlayerChest => _player.GlobalPosition + Vector3.Up * (_player.Sneaking ? 0.8f : 1.2f);

    /// <summary>Fires plasma or charges a laser. Returns true while it must hold still.</summary>
    private bool UseWeapon(float playerDist, float dt)
    {
        if (!Species.Armed || IsDecoy) return false;
        if (_laserCharge > 0) { UpdateLaser(dt); return true; }
        if (_weaponCooldown > 0 || !_seesPlayer || playerDist < 3f || playerDist > Species.WeaponRange || _player.Dead) return false;
        var eye = EyePosition;
        // Thermal sight can see you through a wall; their weapons can't shoot through one.
        if (!Build.LineOfSight(this, eye, PlayerChest, new Godot.Collections.Array<Rid> { GetRid(), _player.GetRid() })) return false;

        if (Species.Has(Trait.PlasmaWeapon))
        {
            var aim = PlayerChest + new Vector3(_rng.RandfRange(-0.5f, 0.5f), _rng.RandfRange(-0.2f, 0.3f), _rng.RandfRange(-0.5f, 0.5f));
            PlasmaBolt.Fire(this, eye, aim, Species.BoltSpeed, Species.WeaponDamage, Species.EyeColor);
            Main.Instance.Audio.Play(Sfx.Plasma, GlobalPosition);
            _weaponCooldown = Species.WeaponCooldown * _rng.RandfRange(0.7f, 1.3f);
            _strafeTimer = _rng.RandfRange(0.6f, 1.4f);
            _strafeSign = _rng.Randf() < 0.5f ? -1f : 1f;
            if (playerDist < 45f) Discover(Trait.PlasmaWeapon);
            return false;
        }

        // Laser: a visible aiming line first.
        _laserCharge = 1.15f;
        _laserAim = PlayerChest;
        _laserBeam = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 1f, RadialSegments = 6 },
            MaterialOverride = Build.Transparent(new Color(Species.EyeColor, 0.55f), true),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
        };
        AddChild(_laserBeam);
        Main.Instance.Audio.Play(Sfx.LaserCharge, GlobalPosition);
        if (playerDist < 30f)
        {
            Main.Instance.Hud.Log("A thin line of light settles on you.", new Color(1f, 0.4f, 0.4f));
            _player.Stats.AddPanic(10f);
        }
        UpdateLaser(0f);
        return true;
    }

    private void UpdateLaser(float dt)
    {
        _facePlayer = true;
        // The aim lags behind you: move and it slides off; get behind cover and it's blocked.
        _laserAim = _laserAim.MoveToward(PlayerChest, 2.4f * dt);
        _laserCharge -= dt;
        var eye = EyePosition;
        var dir = (_laserAim - eye).Normalized();
        var space = GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(eye, eye + dir * Species.WeaponRange, Layers.Sight | Layers.Player, new Godot.Collections.Array<Rid> { GetRid() });
        var hit = space.IntersectRay(query);
        var end = hit.Count > 0 ? (Vector3)hit["position"] : eye + dir * Species.WeaponRange;
        DrawBeam(eye, end, _laserCharge > 0 ? 1f : 6f);

        if (_laserCharge > 0) return;
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Player p)
            p.TakeDamage(Species.WeaponDamage * _rng.RandfRange(0.85f, 1.15f), this, bleedChance: 0.7f);
        Main.Instance.Audio.Play(Sfx.LaserFire, GlobalPosition);
        var flash = new OmniLight3D { LightColor = Species.EyeColor, OmniRange = 5f, LightEnergy = 5f };
        Main.Instance.WorldRoot.AddChild(flash);
        flash.GlobalPosition = end;
        var t = flash.CreateTween();
        t.TweenProperty(flash, "light_energy", 0f, 0.35f);
        t.TweenCallback(Callable.From(flash.QueueFree));
        if (_player.GlobalPosition.DistanceTo(GlobalPosition) < 45f) Discover(Trait.LaserWeapon);
        _weaponCooldown = Species.WeaponCooldown * _rng.RandfRange(0.8f, 1.2f);
        var beam = _laserBeam;
        _laserBeam = null;
        var bt = beam.CreateTween();
        bt.TweenInterval(0.12f);
        bt.TweenCallback(Callable.From(beam.QueueFree));
    }

    private void DrawBeam(Vector3 from, Vector3 to, float thickness)
    {
        if (_laserBeam == null) return;
        var dir = to - from;
        float len = Mathf.Max(dir.Length(), 0.01f);
        var basis = new Basis(new Quaternion(Vector3.Up, dir / len)) * Basis.FromScale(new Vector3(thickness, len, thickness));
        _laserBeam.GlobalTransform = new Transform3D(basis, (from + to) / 2f);
    }

    private void CancelLaser()
    {
        _laserCharge = 0;
        if (_laserBeam != null) { _laserBeam.QueueFree(); _laserBeam = null; }
    }

    private void TryStunBeam(float playerDist)
    {
        if (!Species.Has(Trait.StunBeam) || _beamCooldown > 0 || !_seesPlayer || playerDist < 3.5f || playerDist > 15f || IsDecoy) return;
        _beamCooldown = _rng.RandfRange(8f, 12f);
        var from = GlobalPosition + Vector3.Up * Mathf.Min(Species.Height * 0.8f, 2f);
        var to = _player.GlobalPosition + Vector3.Up * 1.1f;
        var len = from.DistanceTo(to);
        var beam = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = len },
            MaterialOverride = Build.Glow(Species.EyeColor, 6f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        Main.Instance.WorldRoot.AddChild(beam);
        beam.GlobalPosition = (from + to) / 2f;
        beam.LookAt(to, Vector3.Up);
        beam.RotateObjectLocal(Vector3.Right, Mathf.Pi / 2f);
        var light = new OmniLight3D { LightColor = Species.EyeColor, OmniRange = 4f, LightEnergy = 3f };
        beam.AddChild(light);
        var t = beam.CreateTween();
        t.TweenProperty(beam, "scale", new Vector3(0.1f, 1f, 0.1f), 0.5f);
        t.TweenCallback(Callable.From(beam.QueueFree));
        Main.Instance.Audio.Play(Sfx.Beam, GlobalPosition);
        _player.Stun(2.8f);
        Main.Instance.Hud.Log("A beam of light hits you. Your legs go numb!", new Color(0.8f, 0.6f, 1f));
        Discover(Trait.StunBeam);
    }

    private void Reveal()
    {
        SetState(AlienState.Hunt);
        _player.Stats.AddPanic(35f);
        Main.Instance.Hud.Log("The crate UNFOLDS!", new Color(1f, 0.3f, 0.3f));
        Main.Instance.Audio.Play(Sfx.Shriek, GlobalPosition);
        _player.Shake(1f);
        Discover(Trait.Mimic);
    }

    // ================================================================== movement

    private void GoTo(Vector3 point, float speed)
    {
        _moveTarget = point;
        _moveSpeed = speed;
    }

    private void Move(float dt)
    {
        var v = Velocity;
        var horizontal = Vector3.Zero;
        if (_moveTarget is Vector3 target && State is not (AlienState.Dormant or AlienState.Disguised or AlienState.Stunned or AlienState.Attack))
        {
            _repathTimer -= dt;
            if (_repathTimer <= 0 || target.DistanceTo(_agentTarget) > 1f)
            {
                _repathTimer = 0.5f;
                _agentTarget = target;
                _agent.TargetPosition = target;
            }
            var next = _agent.GetNextPathPosition();
            var dir = (next - GlobalPosition).Flat();
            if (dir.Length() < 0.05f || _agent.IsNavigationFinished()) dir = (target - GlobalPosition).Flat();
            if (dir.Length() > 0.3f) horizontal = dir.Normalized() * _moveSpeed;
        }

        // Knockback decays; movement blends.
        v.X = Mathf.MoveToward(v.X, horizontal.X, 18f * dt);
        v.Z = Mathf.MoveToward(v.Z, horizontal.Z, 18f * dt);
        v.Y = IsOnFloor() ? -0.5f : v.Y - 20f * dt;
        Velocity = v;
        var before = GlobalPosition;
        MoveAndSlide();

        float moved = (GlobalPosition - before).Flat().Length() / Mathf.Max(dt, 0.0001f);
        _dbgHorizontal = horizontal.Length();
        _dbgMoved = moved;
        if (State is not (AlienState.Attack or AlienState.Stunned or AlienState.Dormant))
            _visual.AnimSpeed = Mathf.Lerp(_visual.AnimSpeed, Mathf.Clamp(moved / 4f, 0.1f, 1.5f), 0.1f);

        // Turn toward travel direction (or the player).
        var face = _facePlayer ? (_player.GlobalPosition - GlobalPosition).Flat() : horizontal;
        if (face.LengthSquared() > 0.01f)
        {
            float targetYaw = Mathf.Atan2(-face.X, -face.Z);
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, targetYaw, 1f - Mathf.Exp(-8f * dt)), 0);
        }

        // A closed door in the way: work the handle or break through.
        Door blocking = horizontal.Length() > 0.5f ? ClosedDoorAhead(horizontal) : null;
        if (blocking != null) HandleDoor(blocking, dt);
        else _doorTimer = 0;

        // Stuck on something else: shake loose.
        if (blocking == null && horizontal.Length() > 0.5f && moved < 0.3f)
        {
            _stuckTimer += dt;
            if (_stuckTimer > 2.5f)
            {
                _stuckTimer = 0;
                _wanderPoint = null;
                if (State == AlienState.Wander) _stateTimer = 0;
                Velocity += new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1)).Normalized() * 2f;
            }
        }
        else _stuckTimer = Mathf.Max(0, _stuckTimer - dt);
    }

    private Door ClosedDoorAhead(Vector3 heading)
    {
        Door best = null;
        float bestDist = Radius + 1.1f;
        var dir = heading.Normalized();
        foreach (var d in GetTree().GetNodesInGroup(Groups.Doors).OfType<Door>())
        {
            if (d.IsOpen || d.Broken) continue;
            var to = (d.InteractPosition - GlobalPosition).Flat();
            float dist = to.Length();
            if (dist < bestDist && (dist < 0.3f || dir.Dot(to / dist) > 0.2f)) { bestDist = dist; best = d; }
        }
        return best;
    }

    private void HandleDoor(Door door, float dt)
    {
        _doorTimer += dt;
        // Upright ones work the handle. The rest break through.
        if (Species.Plan is BodyPlan.Biped or BodyPlan.Tripod)
        {
            if (_doorTimer > 1.2f)
            {
                _doorTimer = 0;
                door.SetOpen(true, GlobalPosition, this);
                if (_player.GlobalPosition.DistanceTo(GlobalPosition) < 15f)
                    Main.Instance.Hud.Log("You hear a door handle turn.", new Color(1f, 0.6f, 0.6f));
            }
        }
        else if (_doorTimer > 0.9f)
        {
            _doorTimer = 0;
            if (door.Bash(Species.Damage * 0.9f, this) && _player.GlobalPosition.DistanceTo(GlobalPosition) < 25f)
                Main.Instance.Hud.Log("Wood splinters. A door gives way somewhere close.", new Color(1f, 0.5f, 0.5f));
        }
    }

    // ================================================================== damage

    public void TakeDamage(float amount, Vector3 from, float knockback, bool melee, float stun = 0f)
    {
        if (_dead) return;
        if (IsDecoy)
        {
            Main.Instance.Hud.Log("Your weapon passes through it. It comes apart like smoke.", new Color(0.8f, 0.7f, 1f));
            Discover(Trait.Decoys);
            Dissolve(false);
            return;
        }
        if (State == AlienState.Disguised) Reveal();
        if (!melee && Species.Has(Trait.Armored))
        {
            amount *= amount >= 60f ? 0.9f : 0.5f; // heavy rounds punch through
            Discover(Trait.Armored);
        }
        if (melee)
        {
            if (Species.Has(Trait.SoftBodied)) { amount *= 1.8f; Discover(Trait.SoftBodied); }
            if (Species.Has(Trait.Armored))
            {
                amount *= 0.4f;
                Discover(Trait.Armored);
                Main.Instance.Audio.Play(Sfx.Clank, GlobalPosition);
            }
        }
        _regenWhileSeen = 0;
        Velocity += (GlobalPosition - from).Flat().Normalized() * knockback;
        _visual.FlashHit();
        if (stun > 0) Stun(stun);
        _timeSinceHit = 0;
        _lastKnown = _player.GlobalPosition;
        _timeSinceSeen = 0;
        _aggro = 1f;
        ApplyDamage(amount);
        if (_dead) return;

        if (State is AlienState.Grab) return;
        if (Health < Species.MaxHealth * 0.3f && _rng.Randf() < 0.4f) SetState(AlienState.Flee, 3f);
        else if (State is not AlienState.Stunned) SetState(AlienState.Hunt);
    }

    private void Stun(float seconds)
    {
        if (State == AlienState.Grab)
        {
            _player.ReleasedByGrabber();
        }
        SetState(AlienState.Stunned, seconds);
    }

    private void ApplyDamage(float amount)
    {
        Health -= amount;
        if (Health <= 0) Die();
    }

    private void Die()
    {
        if (_dead) return;
        if (State == AlienState.Grab) _player.ReleasedByGrabber();
        CancelLaser();
        _dead = true;
        RemoveFromGroup(Groups.Aliens);
        _shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        Main.Instance.Audio.Play(Sfx.Death, GlobalPosition);
        Main.Instance.Journal.OnKill();
        Main.Instance.Hud.Log("It shudders, and goes still.", new Color(0.7f, 1f, 0.7f));

        var remains = new LootContainer { DisplayName = "Alien Remains" };
        remains.Items.Add(ItemDb.Create("shard"));
        if (_rng.Randf() < 0.35f) remains.Items.Add(ItemDb.Create("cell"));
        Main.Instance.WorldRoot.AddChild(remains);
        remains.GlobalPosition = GlobalPosition;
        Build.Mesh(remains, new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.8f, Height = 0.06f }, new Vector3(0, 0.03f, 0), Build.Glow(Species.EyeColor.Darkened(0.6f), 0.6f), false);

        _visual.Visible = true;
        _visual.Frozen = true;
        var t = CreateTween();
        t.TweenProperty(_visual, "scale", new Vector3(1.3f, 0.05f, 1.3f), 1.2f).SetEase(Tween.EaseType.In);
        t.TweenCallback(Callable.From(QueueFree));
    }

    private void Dissolve(bool silent)
    {
        if (_dead) return;
        if (State == AlienState.Grab && _player.Grabber == this) _player.ReleasedByGrabber();
        _dead = true;
        RemoveFromGroup(Groups.Aliens);
        _shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        if (!silent && Perceived) SpawnFlash(GlobalPosition);
        var t = CreateTween();
        t.TweenMethod(Callable.From<float>(a => _visual.SetAlpha(a)), 1f, 0f, 0.6f);
        t.TweenCallback(Callable.From(QueueFree));
    }

    private void SpawnFlash(Vector3 at)
    {
        var light = new OmniLight3D { LightColor = Species.EyeColor, OmniRange = 6f, LightEnergy = 5f };
        Main.Instance.WorldRoot.AddChild(light);
        light.GlobalPosition = at + Vector3.Up;
        var t = light.CreateTween();
        t.TweenProperty(light, "light_energy", 0f, 0.6f);
        t.TweenCallback(Callable.From(light.QueueFree));
    }

    private void Discover(Trait trait)
    {
        if (!IsDecoy || trait == Trait.Decoys) Main.Instance.Journal.Discover(trait);
    }
}
