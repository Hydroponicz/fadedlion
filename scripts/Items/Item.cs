using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FadedLion;

public enum ItemKind { Food, Drink, Medical, Weapon, Battery, Throwable, Artifact }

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

    // Weapons
    public float Damage, Range, Cooldown, StaminaCost;
    public int Durability;
    public float Knockback;

    // Batteries
    public float Charge;

    public string UseVerb => Kind switch
    {
        ItemKind.Food => "Eat",
        ItemKind.Drink => "Drink",
        ItemKind.Medical => "Use",
        ItemKind.Weapon => "Equip",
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

    public Item(ItemDef def)
    {
        Def = def;
        Durability = def.Durability;
    }

    public string Label => Def.Kind == ItemKind.Weapon ? $"{Def.Name} ({Durability}/{Def.Durability})" : Def.Name;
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
        Add(new ItemDef { Id = "firstaid", Name = "First Aid Kit", Kind = ItemKind.Medical, Weight = 0.8f, Health = 45, StopsBleeding = true });
        Add(new ItemDef { Id = "pills", Name = "Anxiety Pills", Kind = ItemKind.Medical, Weight = 0.05f, Panic = -45, Fatigue = 6, Description = "Steadies the hands." });

        // Weapons
        Add(new ItemDef { Id = "bat", Name = "Baseball Bat", Kind = ItemKind.Weapon, Weight = 1.2f, Damage = 24, Range = 1.9f, Cooldown = 0.75f, StaminaCost = 10, Durability = 30, Knockback = 3.5f });
        Add(new ItemDef { Id = "crowbar", Name = "Crowbar", Kind = ItemKind.Weapon, Weight = 1.4f, Damage = 28, Range = 1.7f, Cooldown = 0.8f, StaminaCost = 11, Durability = 60, Knockback = 3f });
        Add(new ItemDef { Id = "knife", Name = "Kitchen Knife", Kind = ItemKind.Weapon, Weight = 0.3f, Damage = 16, Range = 1.3f, Cooldown = 0.4f, StaminaCost = 5, Durability = 20, Knockback = 0.8f });
        Add(new ItemDef { Id = "axe", Name = "Fire Axe", Kind = ItemKind.Weapon, Weight = 2.6f, Damage = 48, Range = 2.0f, Cooldown = 1.25f, StaminaCost = 20, Durability = 40, Knockback = 4.5f });
        Add(new ItemDef { Id = "pipe", Name = "Lead Pipe", Kind = ItemKind.Weapon, Weight = 1.5f, Damage = 22, Range = 1.7f, Cooldown = 0.7f, StaminaCost = 9, Durability = 45, Knockback = 3f });

        // Tools / throwables
        Add(new ItemDef { Id = "battery", Name = "Battery", Kind = ItemKind.Battery, Weight = 0.1f, Charge = 100 });
        Add(new ItemDef { Id = "flare", Name = "Road Flare", Kind = ItemKind.Throwable, Weight = 0.3f, Description = "Burns bright red for a while. Some things may be drawn to it." });
        Add(new ItemDef { Id = "alarm", Name = "Wind-up Alarm Clock", Kind = ItemKind.Throwable, Weight = 0.4f, Description = "Rings loudly once thrown. A distraction... or bait." });

        // Alien
        Add(new ItemDef { Id = "shard", Name = "Pulsing Shard", Kind = ItemKind.Artifact, Weight = 0.2f, Panic = 10, Description = "Warm. It hums when you hold it. Studying it might reveal something about them." });
        Add(new ItemDef { Id = "cell", Name = "Alien Power Cell", Kind = ItemKind.Battery, Weight = 0.3f, Charge = 300, Description = "It fits the flashlight. Somehow." });
    }

    private static void Add(ItemDef def) => All[def.Id] = def;

    public static Item Create(string id) => new(All[id]);

    private static readonly Dictionary<string, (string id, float weight)[]> LootTables = new()
    {
        ["fridge"] = new[] { ("water", 3f), ("soda", 3f), ("apple", 2f), ("bread", 1.5f), ("coffee", 1f) },
        ["kitchen"] = new[] { ("beans", 3f), ("chips", 2f), ("knife", 1.2f), ("chocolate", 1f), ("water", 1f), ("battery", 0.6f) },
        ["cabinet"] = new[] { ("bandage", 3f), ("pills", 1.5f), ("battery", 2f), ("firstaid", 0.7f), ("flare", 0.8f), ("alarm", 1f) },
        ["wardrobe"] = new[] { ("bat", 1f), ("battery", 1.5f), ("chocolate", 1f), ("bandage", 1f), ("alarm", 0.6f) },
        ["shed"] = new[] { ("crowbar", 1.2f), ("axe", 0.6f), ("pipe", 1.2f), ("flare", 1.5f), ("battery", 1f) },
        ["car"] = new[] { ("flare", 2f), ("water", 1.5f), ("chips", 1.5f), ("firstaid", 0.6f), ("battery", 1f), ("crowbar", 0.5f) },
    };

    public static List<Item> RollLoot(string table, RandomNumberGenerator rng)
    {
        var result = new List<Item>();
        if (!LootTables.TryGetValue(table, out var entries)) return result;
        int count = rng.RandiRange(0, 3);
        float total = entries.Sum(e => e.weight);
        for (int i = 0; i < count; i++)
        {
            float roll = rng.Randf() * total;
            foreach (var (id, w) in entries)
            {
                roll -= w;
                if (roll <= 0) { result.Add(Create(id)); break; }
            }
        }
        return result;
    }
}
