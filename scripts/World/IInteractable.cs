using Godot;

namespace FadedLion;

public interface IInteractable
{
    string Prompt { get; }
    Vector3 InteractPosition { get; }
    bool CanInteract { get; }
    void Interact(Player player);
}
