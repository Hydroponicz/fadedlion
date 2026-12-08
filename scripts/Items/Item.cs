using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FadedLion;

public enum ItemKind { Food, Drink, Medical, Weapon, Gun, Ammo, Battery, Throwable, Artifact, Radio }

public sealed class ItemDef
{
    public string Id;
    public string Name;
    public ItemKind Kind;
    public float Weight;
    public string Description = "";

    // Consumables (negative = reduces the stat)
    public float Hunger, Thirst, Fatigue, Health, Panic;
    public bool StopsBleeding;
    public bool TreatsBurns;

    // Weapons
    public float Damage, Range, Cooldown, StaminaCost;
    public int Durability;
    public float Knockback;

    // Firearms
    public string AmmoId;
    public int MagSize;
    public int Pellets = 1;
    public float FireInterval, Spread, ReloadTime, NoiseRadius, Recoil, AimFov = 50f;
    public bool Automatic;

    // Ammo stacks (Weight is per round)
    public int MinStack = 1, MaxStack = 1;

    // Batteries
    public float Charge;

    public string UseVerb => Kind switch
    {
        ItemKind.Food => "Eat",
        ItemKind.Drink => "Drink",
        ItemKind.Medical => "Use",
        ItemKind.Weapon => "Equip",
        ItemKind.Gun => "Equip",
        ItemKind.Ammo => "Reload",
        ItemKind.Radio => "Listen",
        ItemKind.Battery => "Load",
        ItemKind.Throwable => "Throw",
        ItemKind.Artifact => "Study",
        _ => "Use",
    };
}

public sealed class Item
{
    public ItemDef Def { get; }
    public int Durability;
    public int Count = 1;   // rounds in an ammo stack
    public int Loaded;      // rounds in a gun's magazine

    public Item(ItemDef def)
    {
        Def = def;
        Durability = def.Durability;
    }

    public float Weight => Def.Kind == ItemKind.Ammo ? Def.Weight * Count : Def.Weight;

    public string Label => Def.Kind switch
    {
        ItemKind.Weapon => $"{Def.Name} ({Durability}/{Def.Durability})",
        ItemKind.Gun => $"{Def.Name} [{Loaded}/{Def.MagSize}]",
        ItemKind.Ammo => $"{Def.Name} x{Count}",
        _ => Def.Name,
    };
}

public static class ItemDb
{
    public static readonly Dictionary<string, ItemDef> All = new();

    static ItemDb()
    {
        // Food & drink
        Add(new ItemDef { Id = "beans", Name = "Canned Beans", Kind = ItemKind.Food, Weight = 0.6f, Hunger = -35, Thirst = 5, Description = "Cold, but filling." });
        Add(new ItemDef { Id = "chips", Name = "Bag of Chips", Kind = ItemKind.Food, Weight = 0.2f, Hunger = -14, Thirst = 8 });
        Add(new ItemDef { Id = "apple", Name = "Apple", Kind = ItemKind.Food, Weight = 0.2f, Hunger = -12, Thirst = -6 });
        Add(new ItemDef { Id = "bread", Name = "Stale Bread", Kind = ItemKind.Food, Weight = 0.3f, Hunger = -22, Thirst = 4 });
        Add(new ItemDef { Id = "chocolate", Name = "Chocolate Bar", Kind = ItemKind.Food, Weight = 0.1f, Hunger = -10, Panic = -10, Description = "A small comfort." });
        Add(new ItemDef { Id = "water", Name = "Water Bottle", Kind = ItemKind.Drink, Weight = 0.5f, Thirst = -45 });
        Add(new ItemDef { Id = "soda", Name = "Can of Soda", Kind = ItemKind.Drink, Weight = 0.35f, Thirst = -25, Fatigue = -6 });
        Add(new ItemDef { Id = "coffee", Name = "Cold Coffee", Kind = ItemKind.Drink, Weight = 0.35f, Thirst = -10, Fatigue = -28 });

        // Medical
        Add(new ItemDef { Id = "bandage", Name = "Bandage", Kind = ItemKind.Medical, Weight = 0.1f, Health = 8, StopsBleeding = true });
        Add(new ItemDef { Id = "firstaid", Name = "First Aid Kit", Kind = ItemKind.Medical, Weight = 0.8f, Health = 45, StopsBleeding = true, TreatsBurns = true });
        Add(new ItemDef { Id = "pills", Name = "Anxiety Pills", Kind = ItemKind.Medical, Weight = 0.05f, Panic = -45, Fatigue = 6, Description = "Steadies the hands." });

        // Weapons
        Add(new ItemDef { Id = "bat", Name = "Baseball Bat", Kind = ItemKind.Weapon, Weight = 1.2f, Damage = 24, Range = 1.9f, Cooldown = 0.75f, StaminaCost = 10, Durability = 30, Knockback = 3.5f });
        Add(new ItemDef { Id = "crowbar", Name = "Crowbar", Kind = ItemKind.Weapon, Weight = 1.4f, Damage = 28, Range = 1.7f, Cooldown = 0.8f, StaminaCost = 11, Durability = 60, Knockback = 3f });
        Add(new ItemDef { Id = "knife", Name = "Kitchen Knife", Kind = ItemKind.Weapon, Weight = 0.3f, Damage = 16, Range = 1.3f, Cooldown = 0.4f, StaminaCost = 5, Durability = 20, Knockback = 0.8f });
        Add(new ItemDef { Id = "axe", Name = "Fire Axe", Kind = ItemKind.Weapon, Weight = 2.6f, Damage = 48, Range = 2.0f, Cooldown = 1.25f, StaminaCost = 20, Durability = 40, Knockback = 4.5f });
        Add(new ItemDef { Id = "pipe", Name = "Lead Pipe", Kind = ItemKind.Weapon, Weight = 1.5f, Damage = 22, Range = 1.7f, Cooldown = 0.7f, StaminaCost = 9, Durability = 45, Knockback = 3f });

        // Firearms. Every shot is heard for a long way.
        Add(new ItemDef { Id = "pistol", Name = "9mm Pistol", Kind = ItemKind.Gun, Weight = 0.9f, AmmoId = "ammo_9mm", MagSize = 15, Damage = 22, FireInterval = 0.16f, Spread = 1.4f, ReloadTime = 1.6f, NoiseRadius = 38f, Recoil = 1.6f, AimFov = 55f });
        Add(new ItemDef { Id = "shotgun", Name = "Pump Shotgun", Kind = ItemKind.Gun, Weight = 3.4f, AmmoId = "ammo_12", MagSize = 5, Pellets = 8, Damage = 10, FireInterval = 0.9f, Spread = 5.5f, ReloadTime = 3.0f, NoiseRadius = 48f, Recoil = 5f, AimFov = 58f });
        Add(new ItemDef { Id = "rifle", Name = "Bolt-Action Rifle (.308)", Kind = ItemKind.Gun, Weight = 4f, AmmoId = "ammo_308", MagSize = 5, Damage = 80, FireInterval = 1.25f, Spread = 1.0f, ReloadTime = 2.8f, NoiseRadius = 65f, Recoil = 6f, AimFov = 22f, Description = "Heavy rounds. Even armour gives way." });
        Add(new ItemDef { Id = "carbine", Name = "Patrol Carbine (5.56)", Kind = ItemKind.Gun, Weight = 3.2f, AmmoId = "ammo_556", MagSize = 30, Damage = 25, FireInterval = 0.095f, Spread = 1.7f, ReloadTime = 2.3f, NoiseRadius = 55f, Recoil = 1.1f, AimFov = 40f, Automatic = true });
        Add(new ItemDef { Id = "ammo_9mm", Name = "9mm Rounds", Kind = ItemKind.Ammo, Weight = 0.012f, MinStack = 6, MaxStack = 22 });
        Add(new ItemDef { Id = "ammo_12", Name = "12ga Shells", Kind = ItemKind.Ammo, Weight = 0.04f, MinStack = 3, MaxStack = 10 });
        Add(new ItemDef { Id = "ammo_308", Name = ".308 Rounds", Kind = ItemKind.Ammo, Weight = 0.025f, MinStack = 3, MaxStack = 10 });
        Add(new ItemDef { Id = "ammo_556", Name = "5.56 Rounds", Kind = ItemKind.Ammo, Weight = 0.012f, MinStack = 10, MaxStack = 30 });

        // Tools / throwables
        Add(new ItemDef { Id = "radio", Name = "Portable Radio", Kind = ItemKind.Radio, Weight = 0.6f, Description = "Batteries still good. Is anyone still out there?" });
        Add(new ItemDef { Id = "burnkit", Name = "Burn Gel", Kind = ItemKind.Medical, Weight = 0.15f, Health = 5, TreatsBurns = true, Description = "Cools and seals burns." });
        Add(new ItemDef { Id = "battery", Name = "Battery", Kind = ItemKind.Battery, Weight = 0.1f, Charge = 100 });
        Add(new ItemDef { Id = "flare", Name = "Road Flare", Kind = ItemKind.Throwable, Weight = 0.3f, Description = "Burns bright red for a while. Some things may be drawn to it." });
        Add(new ItemDef { Id = "alarm", Name = "Wind-up Alarm Clock", Kind = ItemKind.Throwable, Weight = 0.4f, Description = "Rings loudly once thrown. A distraction... or bait." });

        // Alien
        Add(new ItemDef { Id = "shard", Name = "Pulsing Shard", Kind = ItemKind.Artifact, Weight = 0.2f, Panic = 10, Description = "Warm. It hums when you hold it. Studying it might reveal something about them." });
        Add(new ItemDef { Id = "cell", Name = "Alien Power Cell", Kind = ItemKind.Battery, Weight = 0.3f, Charge = 300, Description = "It fits the flashlight. Somehow." });
    }

    private static void Add(ItemDef def) => All[def.Id] = def;

    public static Item Create(string id, RandomNumberGenerator rng = null)
    {
        var def = All[id];
        var item = new Item(def);
        if (def.Kind == ItemKind.Ammo) item.Count = rng != null ? rng.RandiRange(def.MinStack, def.MaxStack) : def.MaxStack;
        if (def.Kind == ItemKind.Gun) item.Loaded = rng != null ? rng.RandiRange(0, def.MagSize) : def.MagSize;
        return item;
    }

    private static readonly Dictionary<string, (string id, float weight)[]> LootTables = new()
    {
        ["fridge"] = new[] { ("water", 3f), ("soda", 3f), ("apple", 2f), ("bread", 1.5f), ("coffee", 1f) },
        ["kitchen"] = new[] { ("beans", 3f), ("chips", 2f), ("knife", 1.2f), ("chocolate", 1f), ("water", 1f), ("battery", 0.6f) },
        ["cabinet"] = new[] { ("bandage", 3f), ("pills", 1.5f), ("battery", 2f), ("firstaid", 0.7f), ("burnkit", 0.8f), ("flare", 0.8f), ("alarm", 1f), ("ammo_9mm", 0.5f) },
        ["wardrobe"] = new[] { ("bat", 1f), ("battery", 1.5f), ("chocolate", 1f), ("bandage", 1f), ("alarm", 0.6f), ("radio", 0.4f), ("ammo_9mm", 0.6f) },
        ["shed"] = new[] { ("crowbar", 1.2f), ("axe", 0.6f), ("pipe", 1.2f), ("flare", 1.5f), ("battery", 1f), ("ammo_12", 0.8f), ("shotgun", 0.25f) },
        ["car"] = new[] { ("flare", 2f), ("water", 1.5f), ("chips", 1.5f), ("firstaid", 0.6f), ("battery", 1f), ("crowbar", 0.5f), ("ammo_9mm", 0.4f) },
        ["gunsafe"] = new[] { ("rifle", 1f), ("shotgun", 1.2f), ("pistol", 1f), ("ammo_308", 2f), ("ammo_12", 2f), ("ammo_9mm", 2f) },
        ["police"] = new[] { ("pistol", 1f), ("ammo_9mm", 3f), ("carbine", 0.35f), ("ammo_556", 1f), ("shotgun", 0.4f), ("ammo_12", 1f), ("bandage", 1f), ("flare", 1f) },
        ["military"] = new[] { ("carbine", 1.2f), ("ammo_556", 3f), ("ammo_308", 1f), ("firstaid", 1.5f), ("burnkit", 1.5f), ("ammo_12", 1f), ("pills", 0.6f), ("battery", 1f), ("flare", 1f) },
    };

    public static List<Item> RollLoot(string table, RandomNumberGenerator rng)
    {
        var result = new List<Item>();
        if (!LootTables.TryGetValue(table, out var entries)) return result;
        int count = table is "military" or "gunsafe" ? rng.RandiRange(2, 4) : rng.RandiRange(0, 3);
        float total = entries.Sum(e => e.weight);
        for (int i = 0; i < count; i++)
        {
            float roll = rng.Randf() * total;
            foreach (var (id, w) in entries)
            {
                roll -= w;
                if (roll <= 0) { result.Add(Create(id, rng)); break; }
            }
        }
        return result;
    }
}
