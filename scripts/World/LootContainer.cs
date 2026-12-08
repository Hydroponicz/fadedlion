using System.Collections.Generic;
using Godot;

namespace FadedLion;

/// <summary>Anything that can be searched: fridges, cabinets, car trunks, alien remains.</summary>
public partial class LootContainer : Node3D, IInteractable
{
    public string DisplayName = "Cabinet";
    public readonly List<Item> Items = new();
    public bool Searched { get; private set; }

    public string Prompt => Searched ? (Items.Count > 0 ? $"Take from {DisplayName} ({Items.Count})" : $"{DisplayName} (empty)") : $"Search {DisplayName}";
    public Vector3 InteractPosition => GlobalPosition + Vector3.Up * 0.6f;
    public bool CanInteract => !Searched || Items.Count > 0;

    public override void _Ready()
    {
        AddToGroup(Groups.Interactable);
    }

    public void Interact(Player player)
    {
        bool first = !Searched;
        Searched = true;
        if (first) NoiseSystem.Emit(GetTree(), GlobalPosition, 4f, NoiseKind.Search, player);
        if (Items.Count == 0)
        {
            Main.Instance.Hud.Log($"The {DisplayName.ToLower()} is empty.");
            return;
        }
        var taken = new List<string>();
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var item = Items[i];
            if (player.Inventory.Add(item))
            {
                Items.RemoveAt(i);
                taken.Add(item.Def.Name);
            }
        }
        if (taken.Count > 0)
        {
            Main.Instance.Hud.Log($"Found: {string.Join(", ", taken)}.");
            Main.Instance.Audio.Play(Sfx.Pickup);
        }
        if (Items.Count > 0)
            Main.Instance.Hud.Log("You can't carry any more. Something was left behind.", new Color(1f, 0.7f, 0.4f));
    }
}
