using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace FadedLion;

/// <summary>
/// The player's notebook. Everything about the visitors starts as "unknown";
/// entries are filled in only by observing them (or studying what's left of them).
/// </summary>
public sealed class FieldJournal
{
    private readonly AlienSpecies _species;
    private readonly HashSet<Trait> _known = new();
    private readonly List<string> _entries = new();
    private readonly RandomNumberGenerator _rng;

    public bool SeenAppearance { get; private set; }
    public int Kills { get; private set; }
    public int KnownCount => _known.Count;
    public int TotalTraits => _species.Traits.Count;

    public FieldJournal(AlienSpecies species, RandomNumberGenerator rng)
    {
        _species = species;
        _rng = rng;
        AddEntry("Something came down three nights ago. The power went out, then the phones, then the TV. Nothing from the government since. I don't know what they are. I'm writing down everything I learn.");
    }

    public void AddNote(string text) => AddEntry(text);

    private void AddEntry(string text)
    {
        var clock = Main.Instance?.Clock;
        string stamp = clock != null ? $"Day {clock.Day}, {clock.TimeString}" : "Day 1";
        _entries.Add($"[color=#8899aa]{stamp}[/color]  {text}");
    }

    public void OnSighting(Alien alien)
    {
        if (SeenAppearance) return;
        SeenAppearance = true;
        var hud = Main.Instance.Hud;
        hud.Banner("FIRST CONTACT");
        hud.Log("You see it. Your mind refuses it for a second.", new Color(1f, 0.4f, 0.4f));
        hud.Log(_species.Description, new Color(0.9f, 0.85f, 1f));
        Main.Instance.Audio.Play(Sfx.Sting);
        Main.Instance.Player.Stats.AddPanic(30f);
        AddEntry($"I saw one. {_species.Description}");
    }

    public void Discover(Trait trait)
    {
        if (!_species.Has(trait) || !_known.Add(trait)) return;
        var info = AlienSpecies.Info[trait];
        AddEntry($"[b]{info.Title}.[/b] {info.Note}");
        Main.Instance.Hud.Log($"Journal updated: {info.Title}  (J)", new Color(0.6f, 1f, 0.75f));
        Main.Instance.Hud.Log(info.Note, new Color(0.75f, 0.9f, 0.8f));
        Main.Instance.Audio.Play(Sfx.Pickup);
    }

    public void OnKill()
    {
        Kills++;
        if (Kills == 1) AddEntry("I killed one. They can die. Whatever is left of it is still warm.");
    }

    public void StudyArtifact()
    {
        var unknown = _species.Traits.Where(t => !_known.Contains(t)).ToList();
        if (unknown.Count == 0)
        {
            Main.Instance.Hud.Log("You turn the shard over. It has nothing more to tell you. It crumbles.");
            return;
        }
        Main.Instance.Hud.Log("You hold the shard. It grows hot. Images flood your mind - not your memories.", new Color(0.8f, 0.7f, 1f));
        Discover(unknown[_rng.RandiRange(0, unknown.Count - 1)]);
    }

    public string BuildText()
    {
        var sb = new StringBuilder();
        sb.Append($"[font_size=22][b]FIELD JOURNAL[/b][/font_size]\n[color=#8899aa]Subject: {(SeenAppearance ? _species.Designation : "Unknown")}   Known behaviours: {_known.Count} / ?   Killed: {Kills}[/color]\n\n");
        sb.Append("[b]APPEARANCE[/b]\n");
        sb.Append(SeenAppearance ? _species.Description : "[color=#666666]I haven't seen one clearly. Not yet.[/color]");
        sb.Append("\n\n");

        foreach (TraitCategory cat in System.Enum.GetValues(typeof(TraitCategory)))
        {
            var known = _species.OrderedTraits.Where(t => AlienSpecies.Info[t].Category == cat && _known.Contains(t)).ToList();
            sb.Append($"[b]{CategoryName(cat)}[/b]\n");
            if (known.Count == 0) sb.Append("[color=#666666]  ???[/color]\n");
            foreach (var t in known)
                sb.Append($"  [color=#8fffb0]{AlienSpecies.Info[t].Title}[/color] - {AlienSpecies.Info[t].Note}\n");
            sb.Append('\n');
        }

        sb.Append("[b]NOTES[/b]\n");
        for (int i = _entries.Count - 1; i >= 0; i--) sb.Append(_entries[i]).Append('\n');
        return sb.ToString();
    }

    private static string CategoryName(TraitCategory c) => c switch
    {
        TraitCategory.Senses => "HOW THEY SENSE",
        TraitCategory.Temperament => "HOW THEY BEHAVE",
        TraitCategory.Quirk => "STRANGE THINGS",
        TraitCategory.Technology => "THEIR TECHNOLOGY",
        TraitCategory.Weakness => "WEAKNESSES",
        _ => c.ToString().ToUpper(),
    };
}
