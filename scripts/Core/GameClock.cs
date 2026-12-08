using Godot;

namespace FadedLion;

/// <summary>
/// Time of day and lighting. 1 real second = 1 game minute by default, so a full day is 24 real minutes.
/// </summary>
public partial class GameClock : Node
{
    public const float DefaultMinutesPerSecond = 1.0f;

    public float TotalMinutes { get; private set; } = 7 * 60 + 30; // day 1, 07:30
    public float SpeedMultiplier { get; set; } = 1f;               // raised while sleeping
    public float LastDeltaMinutes { get; private set; }

    public int Day => (int)(TotalMinutes / 1440f) + 1;
    public float HourF => TotalMinutes % 1440f / 60f;
    public int Hour => (int)HourF;
    public int Minute => (int)(TotalMinutes % 60f);
    public bool IsNight => HourF < 5.5f || HourF >= 20.5f;

    /// <summary>0 = deep night, 1 = full day, smooth across dawn and dusk.</summary>
    public float Daylight
    {
        get
        {
            float h = HourF;
            float dawn = Mathf.SmoothStep(4.5f, 7.0f, h);
            float dusk = 1f - Mathf.SmoothStep(19.0f, 21.5f, h);
            return Mathf.Clamp(Mathf.Min(dawn, dusk), 0f, 1f);
        }
    }

    public string TimeString => $"{Hour:00}:{Minute:00}";

    private DirectionalLight3D _sun;
    private DirectionalLight3D _moon;
    private Godot.Environment _env;

    /// <summary>Jump to an hour of the current day (debug / tests).</summary>
    public void SetHour(float hour)
    {
        TotalMinutes = (Day - 1) * 1440f + hour * 60f;
        UpdateLighting();
    }

    public void Setup(DirectionalLight3D sun, DirectionalLight3D moon, Godot.Environment env)
    {
        _sun = sun;
        _moon = moon;
        _env = env;
        UpdateLighting();
    }

    public override void _Process(double delta)
    {
        LastDeltaMinutes = (float)delta * DefaultMinutesPerSecond * SpeedMultiplier;
        TotalMinutes += LastDeltaMinutes;
        UpdateLighting();
    }

    private void UpdateLighting()
    {
        if (_sun == null) return;
        float d = Daylight;
        // Sun sweeps east->west; angle derived from hour.
        float sunAngle = (HourF - 6f) / 12f * Mathf.Pi; // 0 at 6:00, pi at 18:00
        _sun.Rotation = new Vector3(-Mathf.Clamp(Mathf.Sin(sunAngle), 0.15f, 1f) * 1.2f - 0.2f, sunAngle - Mathf.Pi / 2f, 0);
        _sun.LightEnergy = Mathf.Lerp(0f, 1.15f, d);
        _sun.Visible = d > 0.01f;
        var dawnTint = new Color(1f, 0.62f, 0.4f);
        float warm = 1f - Mathf.Abs(d - 0.5f) * 2f; // strongest mid-transition
        _sun.LightColor = new Color(1f, 0.96f, 0.9f).Lerp(dawnTint, warm * 0.7f);

        _moon.LightEnergy = Mathf.Lerp(0.09f, 0f, d);
        _moon.Visible = d < 0.99f;

        var nightAmbient = new Color(0.05f, 0.07f, 0.12f);
        var dayAmbient = new Color(0.55f, 0.6f, 0.65f);
        _env.AmbientLightColor = nightAmbient.Lerp(dayAmbient, d);
        _env.AmbientLightEnergy = Mathf.Lerp(0.35f, 0.6f, d);

        var nightSky = new Color(0.01f, 0.012f, 0.025f);
        var daySky = new Color(0.52f, 0.6f, 0.66f);
        _env.BackgroundColor = nightSky.Lerp(daySky, d);
        _env.FogLightColor = new Color(0.02f, 0.03f, 0.05f).Lerp(new Color(0.62f, 0.66f, 0.7f), d);
        _env.FogDensity = Mathf.Lerp(0.035f, 0.012f, d);
    }
}
