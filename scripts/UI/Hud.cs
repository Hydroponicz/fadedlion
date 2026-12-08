using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FadedLion;

/// <summary>All on-screen UI, built in code: survival bars, message log, inventory, journal, overlays.</summary>
public partial class Hud : CanvasLayer
{
    private Player _player;
    private GameClock _clock;
    private FieldJournal _journal;

    private Label _time;
    private Label _subtime;
    private readonly Dictionary<string, ProgressBar> _bars = new();
    private RichTextLabel _moodlets;
    private Label _info;
    private VBoxContainer _log;
    private Label _prompt;
    private Label _banner;
    private PanelContainer _inventoryPanel;
    private VBoxContainer _inventoryList;
    private Label _inventoryHeader;
    private string _inventorySignature = "";
    private PanelContainer _journalPanel;
    private RichTextLabel _journalText;
    private PanelContainer _helpPanel;
    private ColorRect _vignette;
    private ShaderMaterial _vignetteMat;
    private ColorRect _damageFlash;
    private ColorRect _sleepFade;
    private Control _grabBox;
    private ProgressBar _grabBar;
    private Control _gameOver;
    private Label _gameOverText;
    private Label _pausedLabel;
    private Control _crosshair;
    private readonly ColorRect[] _crossLines = new ColorRect[4];
    private Label _hitMarker;
    private Label _ammo;
    private Label _compass;
    private ProgressBar _reloadBar;
    private float _helpTimer = 18f;

    public bool PointerOverUi
    {
        get
        {
            var mouse = GetViewport().GetMousePosition();
            return (_inventoryPanel.Visible && _inventoryPanel.GetGlobalRect().HasPoint(mouse))
                || (_journalPanel.Visible && _journalPanel.GetGlobalRect().HasPoint(mouse));
        }
    }

    public void Setup(Player player, GameClock clock, FieldJournal journal)
    {
        _player = player;
        _clock = clock;
        _journal = journal;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Panic vignette
        _vignetteMat = new ShaderMaterial { Shader = new Shader { Code = VignetteShader } };
        _vignette = new ColorRect { Material = _vignetteMat, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_vignette);
        _vignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _damageFlash = FullRect(root, new Color(0.8f, 0f, 0f, 0f));
        _sleepFade = FullRect(root, new Color(0f, 0f, 0f, 0f));

        // Top-left: clock
        var clockBox = new VBoxContainer { Position = new Vector2(20, 14) };
        root.AddChild(clockBox);
        _time = MakeLabel(26, new Color(0.9f, 0.9f, 0.85f));
        _subtime = MakeLabel(14, new Color(0.65f, 0.7f, 0.75f));
        clockBox.AddChild(_time);
        clockBox.AddChild(_subtime);

        // Bottom-left: stats
        var statsPanel = Panel(root);
        statsPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        statsPanel.GrowVertical = Control.GrowDirection.Begin;
        statsPanel.OffsetLeft = 16;
        statsPanel.OffsetBottom = -16;
        statsPanel.OffsetTop = -16;
        var statsBox = new VBoxContainer();
        statsBox.AddThemeConstantOverride("separation", 3);
        statsPanel.AddChild(statsBox);
        AddBar(statsBox, "Health", new Color(0.85f, 0.2f, 0.2f));
        AddBar(statsBox, "Stamina", new Color(0.9f, 0.8f, 0.25f));
        AddBar(statsBox, "Hunger", new Color(0.85f, 0.5f, 0.2f));
        AddBar(statsBox, "Thirst", new Color(0.3f, 0.6f, 0.95f));
        AddBar(statsBox, "Fatigue", new Color(0.55f, 0.5f, 0.8f));
        AddBar(statsBox, "Panic", new Color(0.85f, 0.3f, 0.85f));
        AddBar(statsBox, "Battery", new Color(0.85f, 0.85f, 0.8f));
        _moodlets = new RichTextLabel { BbcodeEnabled = true, FitContent = true, CustomMinimumSize = new Vector2(280, 0), ScrollActive = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        statsBox.AddChild(_moodlets);
        _info = MakeLabel(13, new Color(0.75f, 0.78f, 0.8f));
        statsBox.AddChild(_info);

        // Bottom-right: message log
        _log = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_log);
        _log.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        _log.OffsetLeft = -560;
        _log.OffsetTop = -330;
        _log.OffsetRight = -20;
        _log.OffsetBottom = -20;

        // Interaction prompt
        _prompt = MakeLabel(18, new Color(1f, 0.95f, 0.7f));
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_prompt);
        _prompt.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _prompt.OffsetTop = -150;
        _prompt.OffsetBottom = -120;
        _prompt.OffsetLeft = -300;
        _prompt.OffsetRight = 300;

        // Banner
        _banner = MakeLabel(54, new Color(1f, 0.3f, 0.3f));
        _banner.Modulate = new Color(1, 1, 1, 0);
        _banner.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_banner);
        _banner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _banner.OffsetTop = 110;
        _banner.OffsetLeft = -500;
        _banner.OffsetRight = 500;

        // Grab struggle
        _grabBox = new VBoxContainer { Visible = false };
        root.AddChild(_grabBox);
        _grabBox.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _grabBox.OffsetLeft = -200;
        _grabBox.OffsetRight = 200;
        _grabBox.OffsetTop = 60;
        var grabLabel = MakeLabel(24, new Color(1f, 0.3f, 0.3f));
        grabLabel.Text = "BREAK FREE - MASH [SPACE]";
        grabLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _grabBox.AddChild(grabLabel);
        _grabBar = MakeBar(new Color(0.9f, 0.2f, 0.2f), new Vector2(400, 18));
        _grabBox.AddChild(_grabBar);

        BuildCombatHud(root);
        BuildInventoryPanel(root);
        BuildJournalPanel(root);
        BuildHelpPanel(root);
        BuildGameOver(root);

        _pausedLabel = MakeLabel(40, new Color(1, 1, 1));
        _pausedLabel.Text = "PAUSED\n[Esc] resume";
        _pausedLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _pausedLabel.Visible = false;
        root.AddChild(_pausedLabel);
        _pausedLabel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _pausedLabel.OffsetLeft = -200;
        _pausedLabel.OffsetRight = 200;
        _pausedLabel.OffsetTop = -50;
        _pausedLabel.OffsetBottom = 50;
    }

    // ------------------------------------------------------------------ builders

    private static ColorRect FullRect(Control parent, Color color)
    {
        var rect = new ColorRect { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore };
        parent.AddChild(rect);
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return rect;
    }

    private static Label MakeLabel(int size, Color color)
    {
        var l = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.Off };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        l.AddThemeConstantOverride("shadow_offset_x", 1);
        l.AddThemeConstantOverride("shadow_offset_y", 1);
        return l;
    }

    private static PanelContainer Panel(Control parent, float alpha = 0.55f)
    {
        var p = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.05f, alpha),
            BorderColor = new Color(0.3f, 0.35f, 0.4f, 0.5f),
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(4);
        p.AddThemeStyleboxOverride("panel", style);
        parent.AddChild(p);
        return p;
    }

    private static ProgressBar MakeBar(Color color, Vector2 size)
    {
        var bar = new ProgressBar { ShowPercentage = false, MinValue = 0, MaxValue = 100, CustomMinimumSize = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.1f, 0.1f, 0.12f, 0.9f) });
        return bar;
    }

    private void AddBar(Control parent, string name, Color color)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var label = MakeLabel(13, new Color(0.8f, 0.82f, 0.85f));
        label.Text = name;
        label.CustomMinimumSize = new Vector2(70, 0);
        row.AddChild(label);
        var bar = MakeBar(color, new Vector2(200, 12));
        bar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(bar);
        _bars[name] = bar;
    }

    private void BuildCombatHud(Control root)
    {
        _crosshair = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_crosshair);
        _crosshair.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        for (int i = 0; i < 4; i++)
        {
            _crossLines[i] = new ColorRect { Color = new Color(1, 1, 1, 0.8f), MouseFilter = Control.MouseFilterEnum.Ignore, Size = i < 2 ? new Vector2(2, 8) : new Vector2(8, 2) };
            _crosshair.AddChild(_crossLines[i]);
        }
        _hitMarker = MakeLabel(30, new Color(1f, 1f, 1f));
        _hitMarker.Text = "x";
        _hitMarker.Modulate = new Color(1, 1, 1, 0);
        _hitMarker.HorizontalAlignment = HorizontalAlignment.Center;
        _hitMarker.VerticalAlignment = VerticalAlignment.Center;
        _crosshair.AddChild(_hitMarker);
        _hitMarker.Position = new Vector2(-20, -24);
        _hitMarker.Size = new Vector2(40, 40);

        _reloadBar = MakeBar(new Color(0.9f, 0.9f, 0.85f), new Vector2(80, 4));
        _crosshair.AddChild(_reloadBar);
        _reloadBar.Position = new Vector2(-40, 26);

        _ammo = MakeLabel(22, new Color(0.95f, 0.92f, 0.85f));
        _ammo.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_ammo);
        _ammo.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _ammo.OffsetTop = -60;
        _ammo.OffsetBottom = -24;
        _ammo.OffsetLeft = -300;
        _ammo.OffsetRight = 300;

        _compass = MakeLabel(18, new Color(0.85f, 0.88f, 0.9f));
        _compass.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_compass);
        _compass.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _compass.OffsetTop = 14;
        _compass.OffsetLeft = -300;
        _compass.OffsetRight = 300;
        _compass.OffsetBottom = 44;
    }

    public void HitMarker(bool critical)
    {
        _hitMarker.AddThemeColorOverride("font_color", critical ? new Color(1f, 0.3f, 0.3f) : new Color(1f, 1f, 1f));
        _hitMarker.Modulate = new Color(1, 1, 1, 1);
        var t = _hitMarker.CreateTween();
        t.TweenProperty(_hitMarker, "modulate:a", 0f, 0.3f);
    }

    private static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    private string CompassText(float heading)
    {
        // A strip of the three nearest points, current heading in the middle.
        int idx = (int)Mathf.Round(heading / 45f) % 8;
        string left = CompassPoints[(idx + 7) % 8], right = CompassPoints[(idx + 1) % 8];
        return $"{left}   ·   ·   [ {CompassPoints[idx]} {heading:000} ]   ·   ·   {right}";
    }

    private void BuildInventoryPanel(Control root)
    {
        _inventoryPanel = Panel(root, 0.85f);
        _inventoryPanel.Visible = false;
        _inventoryPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.RightWide);
        _inventoryPanel.OffsetLeft = -380;
        _inventoryPanel.OffsetRight = -16;
        _inventoryPanel.OffsetTop = 70;
        _inventoryPanel.OffsetBottom = -360;
        var box = new VBoxContainer();
        _inventoryPanel.AddChild(box);
        _inventoryHeader = MakeLabel(18, new Color(0.95f, 0.9f, 0.75f));
        box.AddChild(_inventoryHeader);
        var hint = MakeLabel(12, new Color(0.6f, 0.65f, 0.7f));
        hint.Text = "Click an action. [Tab] close. Heavier loads slow you down.";
        box.AddChild(hint);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        _inventoryList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(_inventoryList);
    }

    private void BuildJournalPanel(Control root)
    {
        _journalPanel = Panel(root, 0.92f);
        _journalPanel.Visible = false;
        _journalPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _journalPanel.OffsetLeft = -420;
        _journalPanel.OffsetRight = 420;
        _journalPanel.OffsetTop = -330;
        _journalPanel.OffsetBottom = 330;
        _journalText = new RichTextLabel { BbcodeEnabled = true, ScrollActive = true, CustomMinimumSize = new Vector2(800, 630) };
        _journalText.AddThemeColorOverride("default_color", new Color(0.88f, 0.86f, 0.8f));
        _journalPanel.AddChild(_journalText);
    }

    private void BuildHelpPanel(Control root)
    {
        _helpPanel = Panel(root, 0.75f);
        _helpPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _helpPanel.GrowHorizontal = Control.GrowDirection.Begin;
        _helpPanel.OffsetRight = -16;
        _helpPanel.OffsetLeft = -16;
        _helpPanel.OffsetTop = 14;
        var text = MakeLabel(13, new Color(0.85f, 0.85f, 0.85f));
        text.Text =
            "WASD  move          Mouse  look\n" +
            "Shift  sprint       C / Ctrl  toggle crouch\n" +
            "LMB  fire / swing   RMB  aim down sights\n" +
            "R  reload           Space  shove / break free\n" +
            "E  interact / loot  F  flashlight\n" +
            "Tab  inventory      J  field journal\n" +
            "Z  sleep            Esc  pause      F1  this help\n\n" +
            "Gunshots carry for blocks. Everything out there hears them.\nYou don't know what they are. Watch. Learn. Survive.";
        _helpPanel.AddChild(text);
    }

    private void BuildGameOver(Control root)
    {
        _gameOver = new ColorRect { Color = new Color(0, 0, 0, 0.82f), Visible = false };
        root.AddChild(_gameOver);
        _gameOver.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _gameOverText = MakeLabel(24, new Color(0.9f, 0.85f, 0.8f));
        _gameOverText.HorizontalAlignment = HorizontalAlignment.Center;
        _gameOverText.VerticalAlignment = VerticalAlignment.Center;
        _gameOverText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _gameOver.AddChild(_gameOverText);
        _gameOverText.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    // ------------------------------------------------------------------ public API

    public void Log(string text, Color? color = null)
    {
        if (_log == null) return;
        var label = MakeLabel(15, color ?? new Color(0.9f, 0.9f, 0.9f));
        label.Text = text;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.CustomMinimumSize = new Vector2(540, 0);
        _log.AddChild(label);
        while (_log.GetChildCount() > 8)
        {
            // Remove immediately: QueueFree alone leaves the child counted until frame end (infinite loop).
            var oldest = _log.GetChild(0);
            _log.RemoveChild(oldest);
            oldest.QueueFree();
        }
        var t = label.CreateTween();
        t.TweenInterval(9f);
        t.TweenProperty(label, "modulate:a", 0f, 2f);
        t.TweenCallback(Callable.From(label.QueueFree));
    }

    public void Banner(string text)
    {
        _banner.Text = text;
        var t = _banner.CreateTween();
        t.TweenProperty(_banner, "modulate:a", 1f, 0.3f);
        t.TweenInterval(2.5f);
        t.TweenProperty(_banner, "modulate:a", 0f, 1.5f);
    }

    public void FlashDamage()
    {
        _damageFlash.Color = new Color(0.8f, 0f, 0f, 0.35f);
        var t = _damageFlash.CreateTween();
        t.TweenProperty(_damageFlash, "color:a", 0f, 0.5f);
    }

    public void ShowGameOver(string reason, string summary)
    {
        _gameOver.Visible = true;
        _gameOverText.Text = $"{reason}\n\n{summary}\n\n[R] try again - they'll be different next time.";
        _inventoryPanel.Visible = false;
        _journalPanel.Visible = false;
    }

    // ------------------------------------------------------------------ per-frame

    public override void _Process(double delta)
    {
        if (_player == null) return;
        float dt = (float)delta;

        if (Input.IsActionJustPressed("inventory") && !_player.Dead)
        {
            _inventoryPanel.Visible = !_inventoryPanel.Visible;
            _inventorySignature = "";
        }
        if (Input.IsActionJustPressed("journal") && !_player.Dead)
        {
            _journalPanel.Visible = !_journalPanel.Visible;
            if (_journalPanel.Visible) _journalText.Text = _journal.BuildText();
        }
        if (Input.IsActionJustPressed("help")) { _helpPanel.Visible = !_helpPanel.Visible; _helpTimer = 9999; }
        if (_helpTimer < 9000)
        {
            _helpTimer -= dt;
            if (_helpTimer <= 0) _helpPanel.Visible = false;
        }
        _pausedLabel.Visible = GetTree().Paused;

        bool uiOpen = _inventoryPanel.Visible || _journalPanel.Visible || GetTree().Paused || _gameOver.Visible;
        var wanted = uiOpen ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        if (Input.MouseMode != wanted && DisplayServer.GetName() != "headless") Input.MouseMode = wanted;

        UpdateCombatHud();

        var s = _player.Stats;
        _time.Text = $"Day {_clock.Day}   {_clock.TimeString}";
        _subtime.Text = (_player.Sleeping ? "Sleeping..." : PhaseOfDay()) + $"     Field journal: {_journal.KnownCount} discoveries";
        SetBar("Health", s.Health);
        SetBar("Stamina", s.Stamina);
        SetBar("Hunger", s.Hunger);
        SetBar("Thirst", s.Thirst);
        SetBar("Fatigue", s.Fatigue);
        SetBar("Panic", s.Panic);
        SetBar("Battery", Mathf.Min(_player.Battery, 100f));
        _moodlets.Text = s.Moodlets();

        var flags = new List<string>();
        if (_player.Sneaking) flags.Add("CROUCHED");
        if (_player.Sprinting) flags.Add("SPRINTING");
        if (_player.FlashlightOn) flags.Add(_player.Battery > 100 ? "LIGHT (alien cell)" : "LIGHT ON");
        if (_player.StunTimer > 0) flags.Add("NUMB");
        _info.Text = $"Carrying {_player.Inventory.TotalWeight:0.0} / {Inventory.MaxWeight:0} kg\n{string.Join("  ", flags)}";

        _prompt.Text = _player.Focus != null && !_player.Dead && !_player.Sleeping ? $"[E] {_player.Focus.Prompt}" : "";

        _grabBox.Visible = _player.Grabber != null;
        if (_grabBox.Visible) _grabBar.Value = _player.Grip;

        // Overlays
        float panic = s.PanicNormalized;
        float hurt = Mathf.Clamp(1f - s.Health / 50f, 0f, 1f);
        _vignetteMat.SetShaderParameter("intensity", Mathf.Clamp(panic * 0.9f + hurt * 0.6f, 0f, 1f));
        _vignetteMat.SetShaderParameter("tint", new Color(0.05f + hurt * 0.4f, 0f, 0.05f + panic * 0.12f, 1f));
        _vignetteMat.SetShaderParameter("pulse", panic);
        float sleepTarget = _player.Sleeping ? 0.88f : 0f;
        _sleepFade.Color = new Color(0, 0, 0, Mathf.MoveToward(_sleepFade.Color.A, sleepTarget, dt * 0.8f));

        if (_inventoryPanel.Visible) RefreshInventory();
    }

    private void UpdateCombatHud()
    {
        bool alive = !_player.Dead && !_player.Sleeping;
        _crosshair.Visible = alive;
        _compass.Visible = alive;
        _compass.Text = CompassText(_player.HeadingDegrees);
        var gun = _player.Equipped?.Def.Kind == ItemKind.Gun ? _player.Equipped : null;
        float gap = 6f + (gun != null ? _player.CurrentSpread * 9f : 2f);
        bool aimedGun = gun != null && _player.Aiming;
        foreach (var line in _crossLines) line.Visible = !aimedGun;
        _crossLines[0].Position = new Vector2(-1, -gap - 8);
        _crossLines[1].Position = new Vector2(-1, gap);
        _crossLines[2].Position = new Vector2(-gap - 8, -1);
        _crossLines[3].Position = new Vector2(gap, -1);
        _reloadBar.Visible = _player.Reloading;
        _reloadBar.Value = _player.ReloadProgress * 100f;

        if (gun != null)
            _ammo.Text = $"{gun.Def.Name}    {gun.Loaded} / {gun.Def.MagSize}    [{_player.Inventory.Rounds(gun.Def.AmmoId)}]" + (_player.Reloading ? "   reloading..." : "");
        else if (_player.Equipped != null)
            _ammo.Text = _player.Equipped.Label;
        else _ammo.Text = "";
        _ammo.Visible = alive;
    }

    private string PhaseOfDay()
    {
        float h = _clock.HourF;
        if (h < 5) return "Deep night";
        if (h < 7.5f) return "Dawn";
        if (h < 12) return "Morning";
        if (h < 17) return "Afternoon";
        if (h < 20) return "Evening";
        if (h < 21.5f) return "Nightfall";
        return "Night";
    }

    private void SetBar(string name, float value) => _bars[name].Value = value;

    private void RefreshInventory()
    {
        var inv = _player.Inventory;
        string signature = string.Join("|", inv.Items.Select(i => i.Label)) + (_player.Equipped?.GetHashCode() ?? 0);
        if (signature == _inventorySignature) return;
        _inventorySignature = signature;

        _inventoryHeader.Text = $"INVENTORY   {inv.TotalWeight:0.0} / {Inventory.MaxWeight:0} kg";
        foreach (var child in _inventoryList.GetChildren()) { _inventoryList.RemoveChild(child); child.QueueFree(); }
        if (inv.Items.Count == 0)
        {
            var empty = MakeLabel(14, new Color(0.6f, 0.6f, 0.6f));
            empty.Text = "Nothing. Search cupboards, fridges, cars and sheds (E).";
            empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _inventoryList.AddChild(empty);
            return;
        }
        foreach (var item in inv.Items.OrderBy(i => i.Def.Kind).ThenBy(i => i.Def.Name))
        {
            var row = new HBoxContainer();
            _inventoryList.AddChild(row);
            var name = MakeLabel(14, item == _player.Equipped ? new Color(0.6f, 1f, 0.6f) : new Color(0.9f, 0.9f, 0.88f));
            name.Text = (item == _player.Equipped ? "> " : "") + $"{item.Label}  ({item.Weight:0.0}kg)";
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.TooltipText = item.Def.Description;
            name.MouseFilter = Control.MouseFilterEnum.Pass;
            row.AddChild(name);
            var use = new Button { Text = item == _player.Equipped ? "Holster" : item.Def.UseVerb, FocusMode = Control.FocusModeEnum.None };
            var captured = item;
            use.Pressed += () => { _player.UseItem(captured); _inventorySignature = ""; };
            row.AddChild(use);
            var drop = new Button { Text = "Drop", FocusMode = Control.FocusModeEnum.None };
            drop.Pressed += () => { _player.DropItem(captured); _inventorySignature = ""; };
            row.AddChild(drop);
        }
    }

    private const string VignetteShader = @"
shader_type canvas_item;
uniform float intensity = 0.0;
uniform float pulse = 0.0;
uniform vec4 tint : source_color = vec4(0.0, 0.0, 0.0, 1.0);
void fragment() {
    vec2 uv = UV - 0.5;
    float d = length(uv * vec2(1.2, 1.0)) * 1.5;
    float beat = 1.0 + sin(TIME * (4.0 + pulse * 8.0)) * 0.06 * pulse;
    float a = smoothstep(0.45, 1.05, d * beat) * intensity;
    COLOR = vec4(tint.rgb, a);
}";
}
