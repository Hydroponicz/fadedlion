using Godot;

namespace FadedLion;

/// <summary>
/// Registers all input actions in code so the project works without hand-editing project.godot.
/// Rebind freely in Project Settings > Input Map; existing actions are left untouched.
/// </summary>
public static class InputSetup
{
    public static void Register()
    {
        Keys("move_forward", Key.W, Key.Up);
        Keys("move_back", Key.S, Key.Down);
        Keys("move_left", Key.A, Key.Left);
        Keys("move_right", Key.D, Key.Right);
        Keys("sprint", Key.Shift);
        Keys("sneak", Key.Ctrl, Key.C);
        Keys("interact", Key.E);
        Keys("flashlight", Key.F);
        Keys("shove", Key.Space);
        Keys("inventory", Key.Tab, Key.I);
        Keys("journal", Key.J);
        Keys("sleep", Key.Z);
        Keys("cam_left", Key.Comma);
        Keys("cam_right", Key.Period);
        Keys("pause", Key.Escape);
        Keys("help", Key.F1);
        Keys("restart", Key.R);
        Mouse("attack", MouseButton.Left);
        Mouse("cam_drag", MouseButton.Middle);
        Mouse("zoom_in", MouseButton.WheelUp);
        Mouse("zoom_out", MouseButton.WheelDown);
    }

    private static void Keys(string action, params Key[] keys)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var k in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
    }

    private static void Mouse(string action, MouseButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
