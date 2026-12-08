# Faded Lion

A first-person 3D survival-horror game in **Godot 4.7.2 (.NET / C#)**, in the spirit of zombie-survival sims mixed with
tense, gear-driven shooters. The threat is an **alien invasion you know nothing about**. Three nights ago something
landed. The phones died, then the TV, then the government. The radio is all that's left, and it's getting quieter
every day.

Every run generates a new alien species. You don't know what they look like, how they sense you, whether they want to
kill you, study you or take you away, or what technology they carry. You learn it by watching them and surviving, and
you write it down in your **field journal**.

> No art or audio assets: the town, the creatures and all the sound are generated at runtime from code.

## Running it

1. Install the **.NET 8 SDK** and **Godot 4.7.2 – .NET edition**.
2. Open `project.godot` in Godot. Godot builds the C# project; you can also run `dotnet build` yourself.
3. Press **F5**.

Every run is random. To replay a particular world and species, pass a seed:
`godot --path . -- --seed 12345` (the seed of each run is printed to the console).

## Controls

| Key | Action |
| --- | --- |
| WASD / arrows | Move |
| Mouse | Look |
| Shift | Sprint (loud, uses stamina) |
| C / Ctrl | Toggle crouch (quiet, slow, harder to spot) |
| Left mouse | Fire / swing equipped weapon (or fists) |
| Right mouse | Aim down sights (tighter spread, zoom) |
| R | Reload |
| Space | Shove; mash it to **break free** if something grabs you |
| E | Open/close doors, search containers |
| F | Flashlight (needs batteries) |
| Tab / I | Inventory (eat, drink, equip, load ammo, tune the radio, throw, drop) |
| J | Field journal |
| Z | Sleep (only when tired, calm and nothing is near) |
| Esc | Pause |
| F1 | Toggle help |

## What's in it

**Survival**
- Health, stamina, hunger, thirst, fatigue and **panic**. Panic makes your hands shake (you miss more), and you hear your heartbeat and see the screen close in.
- Bleeding, bandages, first aid, pills, food, drinks and coffee. Carry weight is limited.
- Day/night cycle (24 real minutes per day). Night is darker, more dangerous and brings more landings.
- Sleep fast-forwards time, but you wake up if something gets close.

**Guns**
- Pistol (9mm), pump shotgun (12 gauge), bolt-action rifle (.308) and an automatic carbine (5.56). Each has its own ammo, magazine size, spread, recoil and reload time.
- Ammo comes in loose stacks and weighs something. Reloading takes time and makes noise; sprinting cancels it.
- Aim down sights for a tighter spread. Shots near the top of a creature hit a weak spot for extra damage.
- **Every gunshot is a beacon.** Anything within a few blocks may come to investigate.
- Guns are rare: police cruisers, the occasional bedroom gun safe, and the military checkpoint the last broadcast mentioned.

**The world going quiet**
- A portable radio: tune it for broadcasts. On day one there's still an emergency service; by day three it's mostly static, and the odd survivor's garbled warning about what they've seen. Tuning makes noise.
- Notes left in houses and a field radio log at the checkpoint tell what happened in the first days.

**Stealth & perception**
- First person: you only see what's in front of you. Darkness shortens how far you see; the flashlight beam lengthens it.
- Everything makes noise: footsteps (sprinting is loud, sneaking is quiet), fighting, doors, searching. Aliens may hear it, depending on the species.
- Directional cues for things you can't see: *"You hear a wet clicking to the north-east."*

**The town**
- A procedural grid town: houses with two rooms, doors and searchable furniture, sheds, parks, wrecked cars, working and dead street lamps, and the glowing **impact site**.
- Police cruisers, gun safes and an abandoned **military checkpoint** (sandbags, a truck, supply crates).

**The aliens**, rolled fresh each run (`scripts/Aliens/AlienSpecies.cs`):
- **Body plan**: biped, quadruped, floater, insectoid, amorphous or tripod, each built and animated from primitive shapes, plus random colours, size and eye count.
- **Senses**: keen hearing, near-blind, motion-only vision (stand still!), sees through walls, drawn to light, or recoils from light.
- **Temperament**: predator, stalker (attacks when your back is turned), curious (watches you), pack hunter (shrieks for the others), abductor (grabs you and drags you to the impact site) or territorial.
- **Quirks**: can't move while watched, dormant in daylight, mimics furniture, regenerates.
- **Weapons** (most species, not all): **plasma** bolts you can see coming and sidestep (they burn: bandages don't help, find a burn kit or first aid kit), or a **laser** that sweeps toward you while it charges. Break line of sight before it fires.
- **Technology**: active camouflage, EMP (kills your flashlight, makes lamps flicker), short-range teleport, paralysing beam, smoke decoys.
- **Weakness**: burned by light, stunned by loud noise (throw an alarm clock), soft-bodied or armoured.
- They open doors (if they have hands) or break them down. New landings come as columns of light from the sky, more often at night and as the days pass.

**The field journal (J)**: every category starts as `???`. Entries fill in only when you see the behaviour happen.
Killed aliens leave a **Pulsing Shard**: study it to learn one thing you haven't observed yet. Some also drop an
**Alien Power Cell**, which runs your flashlight for a long time.

## Project layout

```
project.godot / FadedLion.csproj   Godot 4.7.2 .NET project
scenes/Main.tscn                   A single node; everything else is built in code
scripts/
  Core/      Main (bootstrap), GameClock (day/night), NoiseSystem, InputSetup, Build helpers, SelfTest
  World/     TownGenerator, Door, LootContainer, StreetLight, ThrownObject, House, RadioNetwork, Readable
  Items/     Item definitions, loot tables, Inventory
  Player/    First-person Player controller (guns, melee, perception), SurvivalStats
  Aliens/    AlienSpecies (the genome), AlienVisual (procedural body), Alien (behaviour), PlasmaBolt, AlienDirector (pacing), FieldJournal
  UI/        Hud (bars, log, inventory, journal, overlays)
  Audio/     ProceduralAudio (synthesised drone, heartbeat, effects)
```

**Extending it**
- *New alien trait*: add it to the `Trait` enum and `AlienSpecies.Info`, roll it in `AlienSpecies.Generate`, give it behaviour in `Alien.cs`, and call `Discover(Trait.X)` when the player sees it happen.
- *New item*: add an `ItemDef` in `ItemDb` and put it in a loot table. Behaviour by kind lives in `Player.UseItem`.
- *Real art/audio*: `AlienVisual`, the `Build` helpers and `ProceduralAudio.Play` are the swap-in points.

## Developer self-test

A headless smoke test spawns an alien next to the player, checks that every room in town can be reached by
pathfinding, and logs the AI's state:

```bash
godot --headless --path . -- --selftest --seed 42
```

Options: `--items` (scripted loot/use/combat check), `--guns` (aim, fire and reload a rifle at the test alien), `--verbose` (alien navigation debug), `--hour 23`, `--outside`,
`--near`, `--quiet`, `--light`, `--shot out.png` (screenshot; needs a display, not `--headless`).
