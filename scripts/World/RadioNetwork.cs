using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace FadedLion;

/// <summary>
/// What's left of the airwaves. Day one there is still an emergency broadcast; after that the
/// government channels fall silent one by one, until there is only static... and something else.
/// Survivor chatter sometimes carries a real (garbled) hint about this run's species.
/// </summary>
public sealed class RadioNetwork
{
    private readonly AlienSpecies _species;
    private readonly RandomNumberGenerator _rng;
    private readonly Dictionary<int, int> _played = new();

    private static readonly string[][] ByDay =
    {
        new[]
        {
            "EMERGENCY ALERT SYSTEM. This is not a test. Remain indoors. Do not approach unidentified objects or persons. Await further instructions.",
            "...reports of power loss across the eastern seaboard and parts of Europe. Satellite communication has been... we are working to...",
            "...the Department of Defense has not responded to repeated requests for... we're being told the President will address the nation at...",
            "...if you are near a designated shelter, proceed on foot. Do not use vehicles. Repeat, do not use vehicles. Military checkpoints are being...",
        },
        new[]
        {
            "...this is Fort... station... all units fall back to the river line. I say again, fall back. They do not show on radar. They do not...",
            "...anyone receiving, this is an automated relay. Federal emergency services are unable to... Federal emergency services are unable to...",
            "...ham operator in the valley, anyone? Lost contact with Denver, Chicago, Atlanta. Nobody's answering on the government bands. Nobody.",
            "...[the emergency broadcast tone plays for a long time. No message follows.]",
        },
        new[]
        {
            "...is anyone... we're in the high school gym, twelve of us... they came in through the... [static]",
            "...[a looping automated message, half-erased:] ...remain indoors... remain indoors... remain...",
            "...this is... I don't know who's still out there. If you're hearing this, the government's gone. It's just us. Don't... don't use the...",
        },
    };

    private static readonly string[] Late =
    {
        "...[nothing but static. Somewhere under it, a slow pulse, like breathing.]",
        "...[a series of tones in no scale you know. They repeat. They are getting closer together.]",
        "...[a voice says the name of this town, very clearly. Then it says it again, backwards.]",
        "...[static. Then your own footsteps, played back to you, a few seconds late.]",
        "...[numbers, read in a flat voice. Eleven. Four. Eleven. Four. The voice is not human.]",
    };

    public RadioNetwork(AlienSpecies species, RandomNumberGenerator rng)
    {
        _species = species;
        _rng = rng;
    }

    public void Tune(Player player)
    {
        var main = Main.Instance;
        int day = main.Clock.Day;
        main.Audio.Play(Sfx.Static);
        NoiseSystem.Emit(player.GetTree(), player.GlobalPosition, 10f, NoiseKind.Radio, player);

        string message;
        // Survivors who saw something. True information, badly garbled.
        if (day >= 2 && _rng.Randf() < 0.35f)
        {
            var t = _species.Traits.ElementAt(_rng.RandiRange(0, _species.Traits.Count - 1));
            message = $"...survivor broadcast: \"...listen, they... {AlienSpecies.Info[t].Title.ToLower()}... I swear, {AlienSpecies.Info[t].Note.ToLower()}\"";
        }
        else if (day - 1 < ByDay.Length)
        {
            var lines = ByDay[day - 1];
            _played.TryGetValue(day, out int i);
            _played[day] = i + 1;
            message = lines[i % lines.Length];
        }
        else message = Late[_rng.RandiRange(0, Late.Length - 1)];

        // Each day the signal gets worse.
        float corruption = Mathf.Clamp(0.04f + (day - 1) * 0.12f, 0f, 0.55f);
        main.Hud.Log($"RADIO: {Corrupt(message, corruption)}", new Color(0.7f, 0.85f, 0.7f));
        if (day >= 3) player.Stats.AddPanic(6f);
    }

    private string Corrupt(string text, float amount)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c != ' ' && c != '.' && _rng.Randf() < amount) sb.Append(_rng.Randf() < 0.5f ? '-' : '#');
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
