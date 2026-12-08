using Godot;

namespace FadedLion;

/// <summary>
/// The body keeps score. Hunger, thirst and fatigue rise with game time; stamina and panic with real time.
/// </summary>
public sealed class SurvivalStats
{
    public float Health = 100f;
    public float Stamina = 100f;
    public float Hunger = 10f;
    public float Thirst = 10f;
    public float Fatigue = 5f;
    public float Panic = 0f;
    public bool Bleeding;
    public float BurnTimer;

    /// <summary>Panic as 0..1, drives vignette, heartbeat and shaky hands.</summary>
    public float PanicNormalized => Panic / 100f;

    public void Tick(float gameMinutes, float realDelta, bool exerting, bool resting)
    {
        // Needs
        Hunger = Mathf.Min(100, Hunger + gameMinutes * 0.065f);
        Thirst = Mathf.Min(100, Thirst + gameMinutes * 0.09f);
        if (resting)
            Fatigue = Mathf.Max(0, Fatigue - gameMinutes * 0.25f);
        else
            Fatigue = Mathf.Min(100, Fatigue + gameMinutes * (exerting ? 0.09f : 0.05f));

        // Stamina
        float staminaRegen = Fatigue > 75 ? 6f : 14f;
        if (!exerting) Stamina = Mathf.Min(100, Stamina + staminaRegen * realDelta);

        // Health
        if (Bleeding) Health -= 0.9f * realDelta;
        if (BurnTimer > 0)
        {
            BurnTimer -= realDelta;
            Health -= 0.6f * realDelta;
        }
        if (Hunger >= 90) Health -= 0.25f * realDelta;
        if (Thirst >= 90) Health -= 0.4f * realDelta;
        if (!Bleeding && BurnTimer <= 0 && Hunger < 60 && Thirst < 60 && Health < 100)
            Health = Mathf.Min(100, Health + (resting ? 0.6f : 0.12f) * realDelta);

        // Panic eases naturally when nothing is feeding it.
        Panic = Mathf.Max(0, Panic - 2.5f * realDelta);
    }

    public void AddPanic(float amount) => Panic = Mathf.Clamp(Panic + amount, 0, 100);

    public string Moodlets()
    {
        var parts = new System.Collections.Generic.List<string>();
        if (Bleeding) parts.Add("[color=#ff5050]Bleeding[/color]");
        if (BurnTimer > 0) parts.Add("[color=#ff9030]Burned[/color]");
        if (Hunger > 70) parts.Add(Hunger > 90 ? "[color=#ff7050]Starving[/color]" : "[color=#e0b060]Hungry[/color]");
        if (Thirst > 70) parts.Add(Thirst > 90 ? "[color=#ff7050]Parched[/color]" : "[color=#60b0e0]Thirsty[/color]");
        if (Fatigue > 70) parts.Add(Fatigue > 90 ? "[color=#ff7050]Exhausted[/color]" : "[color=#a0a0c0]Tired[/color]");
        if (Panic > 40) parts.Add(Panic > 75 ? "[color=#ff40ff]Terrified[/color]" : "[color=#c080ff]Panicked[/color]");
        if (Health < 30) parts.Add("[color=#ff3030]Badly hurt[/color]");
        return string.Join("  ", parts);
    }
}
