using Godot;

namespace FadedLion;

/// <summary>A note, a phone screen, a radio log: something someone left behind.</summary>
public partial class Readable : Node3D, IInteractable
{
    public string Title = "Note";
    public string Text = "";
    private bool _read;

    public string Prompt => _read ? $"Read {Title.ToLower()} again" : $"Read {Title.ToLower()}";
    public Vector3 InteractPosition => GlobalPosition + Vector3.Up * 0.1f;
    public bool CanInteract => true;

    public override void _Ready()
    {
        AddToGroup(Groups.Interactable);
        Build.Box(this, new Vector3(0.22f, 0.01f, 0.3f), Vector3.Zero, Build.Glow(new Color(0.85f, 0.82f, 0.7f), 0.25f), false);
    }

    public void Interact(Player player)
    {
        Main.Instance.Hud.Log($"{Title}: \"{Text}\"", new Color(0.92f, 0.88f, 0.75f));
        if (!_read) Main.Instance.Journal.AddNote($"Found a {Title.ToLower()}: \"{Text}\"");
        _read = true;
    }

    public static readonly string[] HouseNotes =
    {
        "Went to find Mom at the church. If you read this, the phones don't work. NOTHING works. Stay inside. - D",
        "Tuesday. Still no TV. The radio guy said the army was coming. Nobody came.",
        "Saw lights over the ridge last night. Not planes. Planes don't stop in the air.",
        "Dear whoever - the cell towers went first. Then the power. Then the sirens stopped too. That was the worst part.",
        "Do NOT go toward the green light. Rick went to look. Rick didn't come back.",
        "Phone screen, 2% battery: 'NO SERVICE'. Last text received: 'mom where are you they're in the str'",
        "Shopping list: water, batteries, canned food, ammo?? (does Walmart even still exist)",
        "If the government had a plan, they'd have told us by now.",
    };
}
