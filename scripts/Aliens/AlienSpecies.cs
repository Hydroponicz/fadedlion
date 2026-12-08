using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FadedLion;

public enum BodyPlan { Biped, Quadruped, Floater, Insectoid, Amorphous, Tripod }

public enum TraitCategory { Senses, Temperament, Quirk, Technology, Weakness }

/// <summary>
/// Everything the visitors could turn out to be. Each run rolls a different combination,
/// and the player only learns what they're dealing with by surviving long enough to observe it.
/// </summary>
public enum Trait
{
    // Senses
    KeenHearing, PoorSight, MotionSight, ThermalSight, LightAttracted, LightAverse,
    // Temperament
    Predator, Stalker, Curious, PackHunter, Abductor, Territorial,
    // Quirks
    FreezesWhenWatched, Nocturnal, Mimic, Regenerating,
    // Technology
    Cloaking, Emp, Blink, StunBeam, Decoys, PlasmaWeapon, LaserWeapon,
    // Weaknesses
    WeakToLight, WeakToSound, SoftBodied, Armored,
}

public sealed class TraitInfo
{
    public Trait Trait;
    public TraitCategory Category;
    public string Title;
    public string Note;   // what the journal says once discovered
}

public sealed class AlienSpecies
{
    public string Designation;
    public BodyPlan Plan;
    public Color SkinColor;
    public Color EyeColor;
    public int EyeCount;
    public float Scale;
    public float Height;
    public string Sound;          // what you hear in the dark
    public string Description;    // revealed when first seen

    public float MaxHealth;
    public float WalkSpeed;
    public float RunSpeed;
    public float Damage;
    public float AttackRange;
    public float AttackCooldown;
    public float SightRange;
    public float HearingMultiplier;
    public float WeaponDamage;
    public float WeaponCooldown;
    public float BoltSpeed;
    public float WeaponRange;
    public bool Armed => Has(Trait.PlasmaWeapon) || Has(Trait.LaserWeapon);

    public readonly HashSet<Trait> Traits = new();
    public bool Has(Trait t) => Traits.Contains(t);

    public static readonly Dictionary<Trait, TraitInfo> Info = new()
    {
        [Trait.KeenHearing] = Make(Trait.KeenHearing, TraitCategory.Senses, "Acute hearing", "They react to the faintest sound. Even creeping footsteps carry."),
        [Trait.PoorSight] = Make(Trait.PoorSight, TraitCategory.Senses, "Near-blind", "I stood in plain view and it didn't see me. They hunt by sound, not sight."),
        [Trait.MotionSight] = Make(Trait.MotionSight, TraitCategory.Senses, "Motion-based vision", "It looked right at me and lost me the moment I froze. They only see movement."),
        [Trait.ThermalSight] = Make(Trait.ThermalSight, TraitCategory.Senses, "Sees through walls", "It followed me through solid walls. Heat? Heartbeat? Walls don't hide me."),
        [Trait.LightAttracted] = Make(Trait.LightAttracted, TraitCategory.Senses, "Drawn to light", "Light pulls them in like moths. Flashlights and flares are beacons - or bait."),
        [Trait.LightAverse] = Make(Trait.LightAverse, TraitCategory.Senses, "Recoils from light", "It flinched away from my flashlight beam. Light drives them back."),

        [Trait.Predator] = Make(Trait.Predator, TraitCategory.Temperament, "Predatory", "No hesitation. The moment it noticed me, it came straight for me."),
        [Trait.Stalker] = Make(Trait.Stalker, TraitCategory.Temperament, "Stalks its prey", "It keeps its distance and follows. It only closes in when my back is turned."),
        [Trait.Curious] = Make(Trait.Curious, TraitCategory.Temperament, "Curious?", "It just... watched me. Studied me. It didn't attack until I gave it a reason."),
        [Trait.PackHunter] = Make(Trait.PackHunter, TraitCategory.Temperament, "Calls the others", "When it spotted me it screamed - and the others came."),
        [Trait.Abductor] = Make(Trait.Abductor, TraitCategory.Temperament, "Takes people", "It didn't try to kill me. It tried to carry me away. Fight free - SPACE - or be taken."),
        [Trait.Territorial] = Make(Trait.Territorial, TraitCategory.Temperament, "Territorial", "It chased me, then gave up and went back. They guard a particular spot."),

        [Trait.FreezesWhenWatched] = Make(Trait.FreezesWhenWatched, TraitCategory.Quirk, "Cannot move while observed", "It doesn't move while I'm looking at it. Don't look away. Don't blink."),
        [Trait.Nocturnal] = Make(Trait.Nocturnal, TraitCategory.Quirk, "Dormant in daylight", "In daylight they go still, like they're sleeping. The night belongs to them."),
        [Trait.Mimic] = Make(Trait.Mimic, TraitCategory.Quirk, "Disguises itself", "That crate wasn't a crate. They can make themselves look like ordinary objects."),
        [Trait.Regenerating] = Make(Trait.Regenerating, TraitCategory.Quirk, "Regenerates", "The wounds I gave it closed up. Finish them quickly or not at all."),

        [Trait.Cloaking] = Make(Trait.Cloaking, TraitCategory.Technology, "Active camouflage", "It was nearly invisible until it was right on top of me. Watch for the shimmer."),
        [Trait.Emp] = Make(Trait.Emp, TraitCategory.Technology, "Electromagnetic interference", "My flashlight died when it got close. Lights flicker around them."),
        [Trait.Blink] = Make(Trait.Blink, TraitCategory.Technology, "Short-range teleport", "It vanished and reappeared closer. Distance means nothing to them."),
        [Trait.StunBeam] = Make(Trait.StunBeam, TraitCategory.Technology, "Paralysing beam", "A beam of light hit me and my legs went numb. They can stop you from running."),
        [Trait.Decoys] = Make(Trait.Decoys, TraitCategory.Technology, "Projects decoys", "I hit it and it dissolved like smoke. Some of them aren't real."),

        [Trait.PlasmaWeapon] = Make(Trait.PlasmaWeapon, TraitCategory.Technology, "Plasma weapons", "They're armed. Slow, glowing bolts of plasma - you can see them coming and sidestep. They burn. Treat burns or they'll keep eating at you."),
        [Trait.LaserWeapon] = Make(Trait.LaserWeapon, TraitCategory.Technology, "Directed-energy weapons", "A thin aiming line finds you, a rising whine, then a beam that goes straight through. When you see the line, break line of sight. Now."),

        [Trait.WeakToLight] = Make(Trait.WeakToLight, TraitCategory.Weakness, "Burned by light", "Its skin blistered under the flashlight. Sustained light hurts them."),
        [Trait.WeakToSound] = Make(Trait.WeakToSound, TraitCategory.Weakness, "Overwhelmed by loud noise", "The alarm clock made it convulse. Loud, sustained noise stuns them."),
        [Trait.SoftBodied] = Make(Trait.SoftBodied, TraitCategory.Weakness, "Soft-bodied", "Blunt force goes right through them. Melee is effective."),
        [Trait.Armored] = Make(Trait.Armored, TraitCategory.Weakness, "Armoured carapace", "My weapon bounced off its shell. Melee barely scratches them and small rounds lose most of their punch. Only heavy rifle rounds really go through."),
    };

    private static TraitInfo Make(Trait t, TraitCategory c, string title, string note) => new() { Trait = t, Category = c, Title = title, Note = note };

    public static AlienSpecies Generate(RandomNumberGenerator rng)
    {
        var s = new AlienSpecies();
        T Pick<T>(IList<T> list) => list[rng.RandiRange(0, list.Count - 1)];

        s.Plan = (BodyPlan)rng.RandiRange(0, 5);
        s.Scale = rng.RandfRange(0.85f, 1.25f);

        var skins = new (Color c, string name)[]
        {
            (new Color(0.55f, 0.6f, 0.62f), "ashen grey"), (new Color(0.2f, 0.28f, 0.22f), "mottled green-black"),
            (new Color(0.62f, 0.55f, 0.45f), "pale, almost human"), (new Color(0.12f, 0.12f, 0.16f), "glossy black"),
            (new Color(0.45f, 0.25f, 0.4f), "bruise-purple"), (new Color(0.75f, 0.72f, 0.65f), "bone white"),
            (new Color(0.3f, 0.35f, 0.5f), "slate blue"),
        };
        var eyes = new (Color c, string name)[]
        {
            (new Color(0.4f, 1f, 0.7f), "green"), (new Color(1f, 0.25f, 0.2f), "red"), (new Color(0.6f, 0.4f, 1f), "violet"),
            (new Color(1f, 0.85f, 0.4f), "amber"), (new Color(0.4f, 0.8f, 1f), "ice-blue"), (new Color(1f, 1f, 1f), "white"),
        };
        var skin = Pick(skins);
        var eye = Pick(eyes);
        s.SkinColor = skin.c;
        s.EyeColor = eye.c;
        s.EyeCount = Pick(new[] { 0, 1, 2, 3, 4, 6, 8 });

        // ------------------------------------------------------------ traits
        // Senses: one or two (exclusive light reactions).
        var senses = new List<Trait> { Trait.KeenHearing, Trait.PoorSight, Trait.MotionSight, Trait.ThermalSight, Trait.LightAttracted, Trait.LightAverse };
        var sense1 = Pick(senses);
        s.Traits.Add(sense1);
        if (rng.Randf() < 0.5f)
        {
            senses.Remove(sense1);
            if (sense1 is Trait.LightAttracted or Trait.LightAverse) { senses.Remove(Trait.LightAttracted); senses.Remove(Trait.LightAverse); }
            if (sense1 is Trait.PoorSight or Trait.ThermalSight) senses.Remove(sense1 == Trait.PoorSight ? Trait.ThermalSight : Trait.PoorSight);
            s.Traits.Add(Pick(senses));
        }

        s.Traits.Add(Pick(new[] { Trait.Predator, Trait.Stalker, Trait.Curious, Trait.PackHunter, Trait.Abductor, Trait.Territorial }));

        var quirks = new List<Trait> { Trait.FreezesWhenWatched, Trait.Nocturnal, Trait.Mimic, Trait.Regenerating };
        if (rng.Randf() < 0.75f) s.Traits.Add(Pick(quirks));

        var tech = new List<Trait> { Trait.Cloaking, Trait.Emp, Trait.Blink, Trait.StunBeam, Trait.Decoys };
        var t1 = Pick(tech);
        s.Traits.Add(t1);
        if (rng.Randf() < 0.35f) { tech.Remove(t1); s.Traits.Add(Pick(tech)); }

        // Most of them are armed. With what, nobody knows until it's fired at them.
        float armedRoll = rng.Randf();
        if (armedRoll < 0.38f) s.Traits.Add(Trait.PlasmaWeapon);
        else if (armedRoll < 0.72f) s.Traits.Add(Trait.LaserWeapon);

        var weak = new List<Trait> { Trait.WeakToLight, Trait.WeakToSound, Trait.SoftBodied, Trait.Armored };
        if (s.Has(Trait.LightAttracted)) weak.Remove(Trait.WeakToLight);
        s.Traits.Add(Pick(weak));

        // ------------------------------------------------------------ stats
        s.MaxHealth = rng.RandfRange(55f, 120f) * s.Scale;
        s.WalkSpeed = rng.RandfRange(1.3f, 2.3f);
        s.RunSpeed = rng.RandfRange(3.8f, 5.9f);
        s.Damage = rng.RandfRange(10f, 22f);
        s.AttackCooldown = rng.RandfRange(1.0f, 1.8f);
        s.SightRange = rng.RandfRange(14f, 22f);
        s.HearingMultiplier = rng.RandfRange(0.8f, 1.2f);
        if (s.Has(Trait.KeenHearing)) s.HearingMultiplier *= 1.9f;
        if (s.Has(Trait.PoorSight)) { s.SightRange *= 0.35f; s.HearingMultiplier *= 1.3f; }
        if (s.Has(Trait.Armored)) s.MaxHealth *= 1.3f;
        if (s.Has(Trait.FreezesWhenWatched)) s.RunSpeed *= 1.35f; // it's fast when you're not looking
        if (s.Has(Trait.Stalker)) s.RunSpeed *= 1.1f;

        if (s.Has(Trait.PlasmaWeapon))
        {
            s.WeaponDamage = rng.RandfRange(14f, 22f);
            s.WeaponCooldown = rng.RandfRange(1.6f, 3.0f);
            s.BoltSpeed = rng.RandfRange(13f, 20f);
            s.WeaponRange = 30f;
        }
        else if (s.Has(Trait.LaserWeapon))
        {
            s.WeaponDamage = rng.RandfRange(24f, 38f);
            s.WeaponCooldown = rng.RandfRange(4f, 6.5f);
            s.WeaponRange = 38f;
        }

        switch (s.Plan)
        {
            case BodyPlan.Biped: s.Height = 2.3f; s.AttackRange = 1.7f; break;
            case BodyPlan.Quadruped: s.Height = 1.2f; s.AttackRange = 1.5f; s.RunSpeed *= 1.1f; break;
            case BodyPlan.Floater: s.Height = 2.2f; s.AttackRange = 1.9f; s.WalkSpeed *= 0.8f; break;
            case BodyPlan.Insectoid: s.Height = 1.0f; s.AttackRange = 1.4f; s.RunSpeed *= 1.15f; break;
            case BodyPlan.Amorphous: s.Height = 1.3f; s.AttackRange = 1.5f; s.RunSpeed *= 0.85f; s.MaxHealth *= 1.2f; break;
            case BodyPlan.Tripod: s.Height = 3.0f; s.AttackRange = 2.2f; break;
        }
        s.Height *= s.Scale;

        // ------------------------------------------------------------ flavour
        string eyeText = s.EyeCount switch
        {
            0 => "no eyes that I could see - just a smooth, featureless face",
            1 => $"a single {eye.name} eye that glows",
            _ => $"{s.EyeCount} glowing {eye.name} eyes",
        };
        float meters = Mathf.Snapped(s.Height, 0.1f);
        s.Description = s.Plan switch
        {
            BodyPlan.Biped => $"Tall and wrong. Stands upright, maybe {meters}m, with limbs far too long and {skin.name} skin. It has {eyeText}.",
            BodyPlan.Quadruped => $"Moves on four jointed legs, low to the ground like a hound, about {meters}m at the shoulder. {Cap(skin.name)} hide, {eyeText}.",
            BodyPlan.Floater => $"It doesn't walk. It drifts a metre above the ground, a {skin.name} mass trailing tendrils. It has {eyeText}.",
            BodyPlan.Insectoid => $"Segmented, many-legged, {skin.name}. It scuttles. Roughly {meters}m tall but long. It has {eyeText}.",
            BodyPlan.Amorphous => $"No fixed shape. A pulsing {skin.name} mass that rolls and reforms. It has {eyeText}.",
            BodyPlan.Tripod => $"Three impossibly thin legs holding a body {meters}m off the ground. {Cap(skin.name)}, with {eyeText}.",
            _ => "Indescribable.",
        };
        s.Sound = s.Plan switch
        {
            BodyPlan.Biped => Pick(new[] { "slow, deliberate footsteps", "a wet clicking", "something breathing in short bursts" }),
            BodyPlan.Quadruped => Pick(new[] { "claws on concrete", "a low, rattling growl", "fast, light footfalls" }),
            BodyPlan.Floater => Pick(new[] { "a low, wavering hum", "a sound like wind chimes", "static, like an untuned radio" }),
            BodyPlan.Insectoid => Pick(new[] { "chittering", "dozens of tiny legs skittering", "a dry rasping" }),
            BodyPlan.Amorphous => Pick(new[] { "something wet sliding", "a deep gurgle", "a slow squelching" }),
            _ => Pick(new[] { "rhythmic metallic tapping", "a deep groan, like a ship's hull", "three-beat thudding" }),
        };

        string[] syllables = { "VEX", "KOR", "ATH", "ZUL", "IRR", "OSS", "NYX", "TAL", "DRE", "UUM" };
        s.Designation = $"Specimen {Pick(syllables)}-{rng.RandiRange(10, 99)}";
        return s;
    }

    private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s[1..];

    public IEnumerable<Trait> OrderedTraits => Traits.OrderBy(t => (int)Info[t].Category).ThenBy(t => (int)t);
}
