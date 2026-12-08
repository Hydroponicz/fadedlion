using System.Collections.Generic;
using System.Linq;

namespace FadedLion;

public sealed class Inventory
{
    public const float MaxWeight = 14f;
    public readonly List<Item> Items = new();

    public float TotalWeight => Items.Sum(i => i.Def.Weight);
    public bool CanCarry(Item item) => TotalWeight + item.Def.Weight <= MaxWeight + 0.001f;

    public bool Add(Item item)
    {
        if (!CanCarry(item)) return false;
        Items.Add(item);
        return true;
    }

    public void Remove(Item item) => Items.Remove(item);
    public int Count(string id) => Items.Count(i => i.Def.Id == id);
}
