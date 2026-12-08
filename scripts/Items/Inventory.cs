using System.Collections.Generic;
using System.Linq;

namespace FadedLion;

public sealed class Inventory
{
    public const float MaxWeight = 20f;
    public readonly List<Item> Items = new();

    public float TotalWeight => Items.Sum(i => i.Weight);
    public bool CanCarry(Item item) => TotalWeight + item.Weight <= MaxWeight + 0.001f;

    public bool Add(Item item)
    {
        if (!CanCarry(item)) return false;
        if (item.Def.Kind == ItemKind.Ammo)
        {
            var stack = Items.FirstOrDefault(i => i.Def.Id == item.Def.Id);
            if (stack != null) { stack.Count += item.Count; return true; }
        }
        Items.Add(item);
        return true;
    }

    public void Remove(Item item) => Items.Remove(item);
    public int Count(string id) => Items.Count(i => i.Def.Id == id);

    public int Rounds(string ammoId) => Items.Where(i => i.Def.Id == ammoId).Sum(i => i.Count);

    /// <summary>Takes up to `wanted` rounds out of ammo stacks; returns how many were taken.</summary>
    public int TakeRounds(string ammoId, int wanted)
    {
        int taken = 0;
        foreach (var stack in Items.Where(i => i.Def.Id == ammoId).ToList())
        {
            int t = System.Math.Min(wanted - taken, stack.Count);
            stack.Count -= t;
            taken += t;
            if (stack.Count <= 0) Items.Remove(stack);
            if (taken >= wanted) break;
        }
        return taken;
    }
}
