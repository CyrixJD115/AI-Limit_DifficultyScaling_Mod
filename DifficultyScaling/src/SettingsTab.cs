using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DifficultyScaling;

/// <summary>
/// Native "Difficulty Scaling" entry in the game's own Settings screen (GameSettingView).
///
/// The Settings screen has a column of tab buttons on the left (FunctionsButtonList: Game,
/// Graphics, Camera, Display, Audio, Controller, PC, Quit; laid out by a LayoutGroup under
/// FunctionsRoot) and one pool of row widgets on the right (SettingElements). Clicking a tab
/// calls GameSettingElement.InitValue(...) on the first N rows and then
/// OnFunctionButtonClick(N), which shows those rows and moves focus into them.
///
/// This class adds a "Difficulty Scaling" tab (a clone of the Audio tab). Clicking it swaps the
/// left column for a second set of tabs, one per section (Modules, Difficulty, Backstab,
/// Blood Moon, Master Mode, General) plus Back. Each section drives the pooled rows exactly
/// like a game page, so everything looks, sounds and navigates (mouse, keyboard, controller)
/// like the rest of the menu. Back, or Cancel while on the left column, brings the original
/// tabs back. A box under the rows explains the selected row.
/// </summary>
internal static class SettingsTab
{
    private const string TabObjectName = "DS_DifficultyTab";
    private const string TabLabel = "Difficulty Scaling";
    private const int RowCount = 12; // the Graphics page uses 12 rows, so the pool and panel fit 12

    // At most 8 pages: with "Back" the column holds 9 buttons, like the game's own list.
    private enum Page { Modules, Difficulty, Backstab, BloodMoon, MasterMode, Challenge, Randomizer, General }
    private static readonly string[] PageNames = { "Modules", "Difficulty", "Backstab", "Blood Moon", "Master Mode", "Challenge", "Randomizer", "General" };

    /// <summary>Per GameSettingView (title screen and pause menu each have one).</summary>
    private sealed class Ui
    {
        public GameSettingView View;
        public Transform Container;
        public bool UsesLayoutGroup;
        public Button Tab;
        public readonly List<GameObject> MainRows = new();     // the game's tab rows + ours
        public readonly List<bool> MainActive = new();
        public readonly List<Button> Sections = new();         // PageNames..., Back
        public readonly List<GameObject> SectionRows = new();
        public readonly List<Button> Ours = new();             // every button we added
        public bool InSub;
    }

    private static readonly Dictionary<IntPtr, Ui> _uis = new();
    private static GameSettingView _view;   // view whose page is open
    private static bool _open;              // one of our sections is shown on the right
    private static int _pending;            // 0 nothing, 1 small refresh, 2 rebuild rows
    private static Page _page = Page.Modules;
    private static int _count;              // rows used by the current section
    private static readonly List<string> _help = new();
    private static int _shownPreset = -2, _shownPresetCount = -1;

    public static void Install()
    {
        if (!Settings.SettingsTabEnabled)
        {
            MelonLogger.Msg($"{Settings.LOG} Settings tab disabled in config ([ui] settings_tab = false)");
            return;
        }
        var inject = Patcher.Hook(nameof(InjectPostfix));
        Patcher.PatchAll(typeof(GameSettingView), "Awake", postfix: inject);
        Patcher.PatchAll(typeof(GameSettingView), "Show", postfix: inject);
        Patcher.PatchAll(typeof(GameSettingView), "OnFunctionButtonClick", prefix: Patcher.Hook(nameof(OtherPagePrefix)));
        Patcher.PatchAll(typeof(GameSettingView), "OnUICancel", prefix: Patcher.Hook(nameof(CancelPrefix)));
        Patcher.PatchAll(typeof(GameSettingView), "ChangeFunctionsButtonsState", postfix: Patcher.Hook(nameof(ChangeStatePostfix)));
        var closed = Patcher.Hook(nameof(ClosedPostfix));
        Patcher.PatchAll(typeof(GameSettingView), "Hide", postfix: closed, required: false);
        Patcher.PatchAll(typeof(GameSettingView), "CloseView", postfix: closed, required: false);

        Settings.Changed += () => { if (_open) _pending = Math.Max(_pending, 1); };
        Settings.Reloaded += () => { if (_open) _pending = Math.Max(_pending, 2); LiveState.MarkCrystalDirty(); };
    }

    /// <summary>The Settings screen is on screen (the HUD behind it is hidden).</summary>
    public static bool MenuVisible
    {
        get
        {
            try
            {
                foreach (var ui in _uis.Values)
                    if (ui.View != null && ui.View.gameObject.activeInHierarchy) return true;
            }
            catch { }
            return false;
        }
    }

    private static T Del<T>(Delegate d) where T : Il2CppSystem.Delegate => DelegateSupport.ConvertDelegate<T>(d);

    private static Ui Get(GameSettingView view)
    {
        if (view == null) return null;
        if (_uis.TryGetValue(view.Pointer, out var ui))
        {
            if (ui.Tab != null) return ui;
            _uis.Remove(view.Pointer); // the view was rebuilt
        }
        return null;
    }

    // ------------------------------------------------------------------ hooks

    private static void OtherPagePrefix() { _open = false; HideInfo(); } // Open() sets it back afterwards

    private static void ClosedPostfix(GameSettingView __instance)
    {
        _open = false;
        HideInfo();
        try { var ui = Get(__instance); if (ui != null && ui.InSub) ExitSub(ui, select: false); } catch { }
        Settings.Flush();
    }

    /// <summary>Cancel on the left column while our sections are shown: back to the game's tabs instead of closing.</summary>
    private static bool CancelPrefix(GameSettingView __instance)
    {
        try
        {
            var ui = Get(__instance);
            if (ui == null || !ui.InSub) return true;
            if ((int)__instance.CurrentMenu != 0) return true; // in the rows: the game returns to the left column
            ExitSub(ui, select: true);
            return false;
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} cancel: {ex.Message}");
            return true;
        }
    }

    /// <summary>The game makes its tabs (non-)interactable when focus moves between tabs and rows: do the same for ours.</summary>
    private static void ChangeStatePostfix(GameSettingView __instance, bool state)
    {
        try
        {
            var ui = Get(__instance);
            if (ui == null) return;
            foreach (var b in ui.Ours) if (b != null) b.interactable = state;
        }
        catch { }
    }

    private static void InjectPostfix(GameSettingView __instance)
    {
        try { Inject(__instance); }
        catch (Exception ex) { MelonLogger.Error($"{Settings.LOG} Could not add the Difficulty Scaling tab: {ex}"); }
    }

    // ------------------------------------------------------------------ injection

    private static void Inject(GameSettingView view)
    {
        if (view == null) return;
        var existing = Get(view);
        if (existing != null)
        {
            // Menu (re)opened: start on the game's tabs, sections hidden.
            if (existing.InSub) ExitSub(existing, select: false);
            else foreach (var row in existing.SectionRows) row?.SetActive(false);
            return;
        }
        var buttons = view.FunctionsButtonList;
        if (buttons == null || buttons.Count < 6) return;
        for (int i = 0; i < buttons.Count; i++)
            if (buttons[i] != null && buttons[i].name == TabObjectName) return; // injected by an older instance

        var template = buttons[4];                         // Audio: present on every platform
        var container = CommonParent(template.transform, buttons[5].transform) ?? template.transform.parent;
        var ui = new Ui { View = view, Container = container, UsesLayoutGroup = container.GetComponent<LayoutGroup>() != null };

        int originalCount = buttons.Count;
        for (int i = 0; i < originalCount; i++)
            if (buttons[i] != null) ui.MainRows.Add(RowOf(buttons[i].transform, container).gameObject);

        // "Difficulty Scaling" goes just above Quit Game (the last tab).
        var quitRow = originalCount > 7 && buttons[7] != null ? RowOf(buttons[7].transform, container) : null;
        var tab = CloneTab(view, template, container, TabObjectName, TabLabel);
        if (tab == null) return;
        var tabRow = RowOf(tab.transform, container);
        if (quitRow != null) tabRow.SetSiblingIndex(quitRow.GetSiblingIndex());
        if (!ui.UsesLayoutGroup && quitRow != null)
        {
            // No LayoutGroup: take Quit's place and move Quit one step down.
            var q = quitRow.GetComponent<RectTransform>();
            var step = q.anchoredPosition - RowOf(buttons[6].transform, container).GetComponent<RectTransform>().anchoredPosition;
            tabRow.GetComponent<RectTransform>().anchoredPosition = q.anchoredPosition;
            q.anchoredPosition += step;
        }
        tab.onClick.AddListener(Del<UnityAction>(new Action(() => EnterSub(ui))));
        ui.Tab = tab;
        ui.MainRows.Add(tabRow.gameObject);
        ui.Ours.Add(tab);

        // The section tabs, hidden until "Difficulty Scaling" is clicked.
        // None of our buttons go into FunctionsButtonList: GameSettingView.Show(showQuit) shows or
        // hides the LAST entry of that list as "Quit Game", so the list must stay as the game built
        // it. Our buttons are locked / unlocked with the game's tabs by ChangeStatePostfix instead.
        var names = PageNames.Concat(new[] { "Back" }).ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            var b = CloneTab(view, template, container, $"DS_Section{i}", names[i]);
            if (b == null) continue;
            var row = RowOf(b.transform, container);
            row.SetAsLastSibling();
            row.gameObject.SetActive(false);
            int page = i;
            if (i < PageNames.Length) b.onClick.AddListener(Del<UnityAction>(new Action(() => OpenSection(ui, (Page)page))));
            else b.onClick.AddListener(Del<UnityAction>(new Action(() => ExitSub(ui, select: true))));
            ui.Sections.Add(b);
            ui.SectionRows.Add(row.gameObject);
            ui.Ours.Add(b);
        }

        _uis[view.Pointer] = ui;
        RelinkNavigation(ui);
        MelonLogger.Msg($"{Settings.LOG} Added the Difficulty Scaling tab to the Settings menu");
    }

    /// <summary>Clone the template tab's whole row (it may sit in a wrapper) with a new label.</summary>
    private static Button CloneTab(GameSettingView view, Button template, Transform container, string name, string label)
    {
        var templateRow = RowOf(template.transform, container);
        var rowGo = Object.Instantiate(templateRow.gameObject, container);
        rowGo.name = name + "_Row";
        rowGo.SetActive(true);
        var btn = FollowPath(rowGo.transform, PathFrom(templateRow, template.transform))?.GetComponent<Button>()
                  ?? rowGo.GetComponentInChildren<Button>(true);
        if (btn == null) { Object.Destroy(rowGo); MelonLogger.Warning($"{Settings.LOG} tab clone has no button"); return null; }
        btn.gameObject.name = name;

        // The clone still carries the Audio label's localizer, which would rewrite our text.
        foreach (var loc in rowGo.GetComponentsInChildren<UILocalizer>(true)) Object.DestroyImmediate(loc);
        foreach (var text in rowGo.GetComponentsInChildren<Text>(true))
        {
            text.text = label;
            if (!text.resizeTextForBestFit) { text.resizeTextMinSize = Math.Max(10, text.fontSize - 8); text.resizeTextMaxSize = text.fontSize; text.resizeTextForBestFit = true; }
        }
        foreach (var tmp in rowGo.GetComponentsInChildren<Il2CppTMPro.TMP_Text>(true))
        {
            tmp.text = label;
            if (!tmp.enableAutoSizing) { tmp.fontSizeMax = tmp.fontSize; tmp.fontSizeMin = Math.Max(10f, tmp.fontSize - 8f); tmp.enableAutoSizing = true; }
        }

        // Same "select" hook the game adds to its own tabs (remembers which tab to return to).
        var trigger = btn.GetComponent<EventTrigger>();
        if (trigger != null)
        {
            var entry = new EventTrigger.Entry { eventID = EventTriggerType.Select };
            entry.callback.AddListener(Del<UnityAction<BaseEventData>>(new Action<BaseEventData>(_ => view.OnFunctionsButtonSelect(btn))));
            trigger.triggers.Add(entry);
        }
        return btn;
    }

    // ------------------------------------------------------------------ sub menu

    private static void EnterSub(Ui ui)
    {
        try
        {
            ui.MainActive.Clear();
            foreach (var row in ui.MainRows) { ui.MainActive.Add(row != null && row.activeSelf); row?.SetActive(false); }
            for (int i = 0; i < ui.SectionRows.Count; i++)
            {
                ui.SectionRows[i].SetActive(true);
                if (!ui.UsesLayoutGroup && i < ui.MainRows.Count) // no LayoutGroup: take the game's tab slots
                    ui.SectionRows[i].GetComponent<RectTransform>().anchoredPosition = ui.MainRows[i].GetComponent<RectTransform>().anchoredPosition;
            }
            ui.InSub = true;
            HideRows(ui.View);
            RelinkNavigation(ui);
            Select(ui, ui.Sections.Count > 0 ? ui.Sections[0] : null);
        }
        catch (Exception ex) { MelonLogger.Error($"{Settings.LOG} Difficulty Scaling menu failed: {ex}"); }
    }

    private static void ExitSub(Ui ui, bool select)
    {
        try
        {
            foreach (var row in ui.SectionRows) row?.SetActive(false);
            for (int i = 0; i < ui.MainRows.Count; i++)
                ui.MainRows[i]?.SetActive(i < ui.MainActive.Count ? ui.MainActive[i] : true);
            ui.InSub = false;
            _open = false;
            HideInfo();
            HideRows(ui.View);
            RelinkNavigation(ui);
            if (select) Select(ui, ui.Tab);
        }
        catch (Exception ex) { MelonLogger.Error($"{Settings.LOG} leaving the Difficulty Scaling menu failed: {ex}"); }
    }

    private static void Select(Ui ui, Button b)
    {
        if (b == null) return;
        ui.View.OnFunctionsButtonSelect(b); // remembered tab = where Cancel from the rows returns
        var es = EventSystem.current;
        if (es != null) es.SetSelectedGameObject(b.gameObject);
    }

    private static void HideRows(GameSettingView view)
    {
        var rows = view.SettingElements;
        if (rows == null) return;
        for (int i = 0; i < rows.Count; i++) rows[i]?.gameObject.SetActive(false);
    }

    private static void OpenSection(Ui ui, Page page)
    {
        _page = page;
        int i = (int)page;
        Open(ui, i < ui.Sections.Count ? ui.Sections[i] : null);
    }

    /// <summary>Keep controller up/down working if the tabs use explicit navigation: chain the visible ones top to bottom.</summary>
    private static void RelinkNavigation(Ui ui)
    {
        var buttons = ui.View.FunctionsButtonList;
        var all = new List<Button>(ui.Ours);
        for (int i = 0; i < buttons.Count; i++) all.Add(buttons[i]);
        var ordered = all.Where(b => b != null && b.gameObject.activeInHierarchy).ToList();
        if (ordered.Count == 0 || ordered[0].navigation.mode != Navigation.Mode.Explicit) return; // automatic navigation follows layout
        ordered.Sort((a, b) => RowOf(a.transform, ui.Container).GetSiblingIndex().CompareTo(RowOf(b.transform, ui.Container).GetSiblingIndex()));
        for (int i = 0; i < ordered.Count; i++)
        {
            var nav = ordered[i].navigation;
            nav.selectOnUp = i > 0 ? ordered[i - 1] : null;
            nav.selectOnDown = i < ordered.Count - 1 ? ordered[i + 1] : null;
            ordered[i].navigation = nav;
        }
    }

    private static Transform CommonParent(Transform a, Transform b)
    {
        for (var x = a; x != null; x = x.parent)
            for (var y = b; y != null; y = y.parent)
                if (x == y) return x;
        return null;
    }

    private static Transform RowOf(Transform t, Transform container)
    {
        while (t.parent != null && t.parent != container) t = t.parent;
        return t;
    }

    private static List<int> PathFrom(Transform root, Transform t)
    {
        var path = new List<int>();
        for (; t != null && t != root; t = t.parent) path.Insert(0, t.GetSiblingIndex());
        return path;
    }

    private static Transform FollowPath(Transform root, List<int> path)
    {
        foreach (var i in path)
        {
            if (root == null || i >= root.childCount) return null;
            root = root.GetChild(i);
        }
        return root;
    }

    /// <summary>Make sure the row pool has at least <paramref name="count"/> rows (it normally does).</summary>
    private static Il2CppSystem.Collections.Generic.List<GameSettingElement> EnsureRows(GameSettingView view, int count)
    {
        var rows = view.SettingElements;
        if (rows == null || rows.Count == 0) return null;
        if (rows.Count >= count) return rows;

        var nav = view.ElementNavigations;
        var navList = new List<NavigationElement>();
        if (nav?.NavigationElementList != null)
            foreach (var n in nav.NavigationElementList) navList.Add(n);

        var template = rows[rows.Count - 1];
        while (rows.Count < count)
        {
            var go = Object.Instantiate(template.gameObject, template.transform.parent);
            go.name = $"DS_Row{rows.Count}";
            foreach (var loc in go.GetComponentsInChildren<UILocalizer>(true)) Object.DestroyImmediate(loc);
            var row = go.GetComponent<GameSettingElement>();
            row.SelectedEvent = Del<Il2CppSystem.Action<GameSettingElement>>(new Action<GameSettingElement>(e => view.OnSetteElementSelect(e)));
            rows.Add(row);
            navList.Add(row);
        }
        if (nav != null) nav.NavigationElementList = new Il2CppReferenceArray<NavigationElement>(navList.ToArray());
        MelonLogger.Msg($"{Settings.LOG} Settings row pool extended to {rows.Count}");
        return rows;
    }

    // ------------------------------------------------------------------ sections

    private static void Open(Ui ui, Button sectionButton)
    {
        try
        {
            var view = ui.View;
            _view = view;
            var rows = EnsureRows(view, RowCount);
            if (rows == null) return;

            BuildAll(rows);

            // Square / "Restore to Default Settings" resets the current section only.
            view._ResetAction = Del<Il2CppSystem.Action>(new Action(ResetPage));

            view.OnFunctionButtonClick(_count, false);
            if (sectionButton != null) view.CurrentFunctionsButton = sectionButton;
            _open = true;
            _shownHelp = null;
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"{Settings.LOG} Difficulty Scaling page failed: {ex}");
        }
    }

    private static void ResetPage()
    {
        switch (_page)
        {
            case Page.Difficulty: Settings.ResetActive(); break;
            case Page.Backstab: Settings.ResetModule(Settings.BackstabModule); break;
            case Page.BloodMoon: Settings.ResetModule(Settings.BloodMoonModule); break;
            case Page.MasterMode: Settings.ResetModule(Settings.MasterModeModule); break;
            case Page.Challenge: Settings.ResetModule(Settings.DeathPenaltyModule); Settings.ResetModule(Settings.HardcoreModule); break;
            case Page.Randomizer: Settings.ResetModule(Settings.RandomizerModule); break;
            case Page.General: Settings.SetNotifications(true); Settings.SetDebug(false); break;
            case Page.Modules:
                foreach (var m in Settings.Modules) Settings.Set(m.Enabled, m.Enabled.Default);
                break;
        }
        _pending = 2;
    }

    /// <summary>Called every frame: info box, live status, deferred refreshes (never rebuild rows inside a widget callback).</summary>
    public static void Tick()
    {
        if (_open && _view != null)
        {
            try
            {
                if (!_view.gameObject.activeInHierarchy) _open = false;
                else
                {
                    UpdateInfo();
                    if (_status != null && Time.realtimeSinceStartup >= _nextStatus)
                    {
                        _nextStatus = Time.realtimeSinceStartup + 1f;
                        UpdateStatusRow();
                    }
                }
            }
            catch { }
        }
        if (!_open) HideInfo();

        if (_pending == 0) return;
        int what = _pending;
        _pending = 0;
        if (!_open || _view == null) return;
        try
        {
            var rows = _view.SettingElements;
            if (rows == null || rows.Count < RowCount) return;
            if (what >= 2) BuildAll(rows);
            else if (_page == Page.Difficulty && (_shownPreset != Settings.ActiveIndex || _shownPresetCount != Settings.Presets.Count))
                BuildPresetRow(rows[1]); // e.g. a slider edit switched a built-in preset to Custom
            else if (_status != null) UpdateStatusRow();
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} page refresh: {ex.Message}");
        }
    }

    private static void BuildAll(Il2CppSystem.Collections.Generic.List<GameSettingElement> rows)
    {
        _help.Clear();
        _statusRow = -1;
        _status = null;
        int r = 0;
        GameSettingElement Next(string help) { _help.Add(help); return rows[r++]; }

        switch (_page)
        {
            case Page.Modules:
                foreach (var m in Settings.Modules)
                {
                    if (m == Settings.BackstabModule && !Backstab.Available)
                    { Locked(Next("Remove AlwaysBackStab.dll from Mods/: its feature is now part of this mod."), m.Name, "Remove AlwaysBackStab.dll"); continue; }
                    var mod = m;
                    Toggle(Next(m.Summary), m.Name, m.Enabled, b => Settings.Set(mod.Enabled, b));
                }
                break;

            case Page.Difficulty:
            {
                var sm = Settings.ScalingModule;
                Toggle(Next(sm.Summary), sm.Name, sm.Enabled, b => Settings.Set(sm.Enabled, b));
                BuildPresetRow(Next("Story, Easy and Normal make the game easier, Adept is the base game, Hard is harder. " +
                                    "Moving any slider below switches to Custom (built-in presets never change)."));
                var c = Settings.Current;
                Slider(Next("Damage enemies deal to you. 100% = base game."), "Enemy Damage", c.MonsterAttack, 0.1f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.MonsterAttack = v));
                Slider(Next("Enemy damage reduction and resistances. Higher = enemies take less damage."), "Enemy Defense", c.MonsterDefense, 0.1f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.MonsterDefense = v));
                Slider(Next("Damage you deal, including backstabs, executions and status effects."), "Player Damage", c.PlayerAttack, 0.1f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.PlayerAttack = v));
                Slider(Next("Your damage reduction and resistances. Poise is never changed."), "Player Defense", c.PlayerDefense, 0.1f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.PlayerDefense = v));
                Slider(Next("Your max HP. Applied immediately, keeping the same share of your bar filled."), "Player Max HP", c.PlayerHp, 0.25f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.PlayerHp = v));
                Slider(Next("Crystals dropped by enemies."), "Crystal Gain", c.Crystal, 0f, 5f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.Crystal = v));
                Slider(Next("How far you can fall without dying. Does not change the timer for falling into the void."), "Fall Tolerance", c.FallHeight, 0.5f, 3f, 0.05f, Settings.Pct, v => Settings.Edit(x => x.FallHeight = v));
                Slider(Next("Extra enemy damage and defense for every NG+ cycle you have completed."), "NG+ Enemy Boost", c.NgPlusStep, 0f, 0.5f, 0.05f,
                    v => v <= 0.0001f ? "Off" : "+" + (v * 100f).ToString("0", CultureInfo.InvariantCulture) + "% / cycle",
                    v => Settings.Edit(x => x.NgPlusStep = v));
                break;
            }

            case Page.Backstab:
                if (!Backstab.Available)
                {
                    Locked(Next("The separate AlwaysBackStab mod is installed. Remove AlwaysBackStab.dll from Mods/ to use this section."),
                           Settings.BackstabModule.Name, "Remove AlwaysBackStab.dll");
                    break;
                }
                ModulePage(Settings.BackstabModule, Next);
                break;

            case Page.BloodMoon:
                ModulePage(Settings.BloodMoonModule, Next);
                Status(Next("Fallen enemies stay dead until the next Blood Moon. Kills and time are tracked per save slot."),
                       r - 1, BloodMoonStatus);
                Enum(Next("Raise the Blood Moon right now: every fallen enemy returns when you next rest."),
                     "Raise Blood Moon", new[] { "Waiting", "Raise Now" }, 0, i =>
                     {
                         if (i != 1) return;
                         _pending = 2;               // the row goes back to "Waiting"
                         if (!Cooldown()) return;    // arrows can fire twice / be mashed
                         BloodMoon.Rise();
                     });
                break;

            case Page.MasterMode:
                ModulePage(Settings.MasterModeModule, Next);
                break;

            case Page.Challenge:
                ModulePage(Settings.DeathPenaltyModule, Next);
                ModulePage(Settings.HardcoreModule, Next);
                Status(Next("Lives left in this save (Hardcore Lives) and the max HP you have lost since your last rest (Death Penalty)."),
                       r - 1, ChallengeStatus);
                Enum(Next("Give this save all of its lives back."), "Restore Lives", new[] { "Ready", "Restore" }, 0, i =>
                {
                    if (i != 1) return;
                    _pending = 2;
                    if (!Cooldown()) return;
                    Challenge.RestoreLives();
                });
                break;

            case Page.Randomizer:
                ModulePage(Settings.RandomizerModule, Next);
                break;

            case Page.General:
                Toggle(Next("Show on-screen messages from this mod, such as \"The Blood Moon rises\"."), "Notifications", Settings.Notifications, Settings.SetNotifications);
                Enum(Next("Show a test message on the HUD once this menu is closed (in game only, not on the title screen)."), "Test Notification",
                     new[] { "Ready", "Show" }, 0, i =>
                     {
                         if (i != 1) return;
                         _pending = 2;
                         if (!Cooldown()) return;
                         Notify.Show("Difficulty Scaling: notifications work.");
                     });
                Toggle(Next("Verbose logging in the MelonLoader console and UserData/DifficultyScaling.log, for bug reports."), "Debug Logging", Settings.Debug, Settings.SetDebug);
                break;
        }
        _count = r;
        _labels.Clear();
        for (int i = 0; i < r; i++)
        {
            string l = null;
            try { l = rows[i].SettingName?.text; } catch { }
            _labels.Add(string.IsNullOrEmpty(l) ? "" : l);
        }
        _shownHelp = null;
    }

    private static int _statusRow = -1;
    private static string _statusShown;
    private static float _nextStatus;
    private static Func<string> _status;

    /// <summary>A read-only "Status" row kept current once a second (see Tick).</summary>
    private static void Status(GameSettingElement row, int index, Func<string> text)
    {
        _statusRow = index;
        _status = text;
        _statusShown = text();
        Locked(row, "Status", _statusShown);
    }

    /// <summary>Keep the page's "Status" row current without rebuilding the page.</summary>
    private static void UpdateStatusRow()
    {
        if (_statusRow < 0 || _statusRow >= _count || _status == null) return;
        var text = _status();
        if (text == _statusShown) return;
        Locked(_view.SettingElements[_statusRow], "Status", text);
        _statusShown = text;
    }

    private static float _lastAction = -10f;
    private static bool Cooldown()
    {
        float now = Time.realtimeSinceStartup;
        if (now - _lastAction < 2f) return false;
        _lastAction = now;
        return true;
    }

    private static string ChallengeStatus()
    {
        if (!Challenge.HasSave) return "Load a save";
        var parts = new List<string>();
        if (Settings.HardcoreModule.Enabled) parts.Add($"{Challenge.LivesLeft} of {Challenge.LivesTotal} lives");
        float hp = Challenge.HpFactor;
        if (Settings.DeathPenaltyModule.Enabled) parts.Add(hp < 0.999f ? $"max HP -{(1f - hp) * 100f:0}%" : "max HP full");
        return parts.Count == 0 ? "Both modules off" : string.Join(" · ", parts);
    }

    private static string BloodMoonStatus() =>
        $"{BloodMoon.KillCount} fallen · {BloodMoon.MinutesLeft:0} min left" + (BloodMoon.NightActive ? " · night!" : "");

    /// <summary>On/off row plus one row per option, all generated from the module definition.</summary>
    private static void ModulePage(Module m, Func<string, GameSettingElement> next)
    {
        Toggle(next(m.Summary), m.Name, m.Enabled, b => Settings.Set(m.Enabled, b));
        foreach (var o in m.Options)
        {
            switch (o)
            {
                case BoolOpt b:
                    Toggle(next(b.Help), b.Label, b.Value, v => Settings.Set(b, v));
                    break;
                case FloatOpt f:
                    Slider(next(f.Help), f.Label, f.Value, f.Min, f.Max, f.Step, f.Format, v => Settings.Set(f, v));
                    break;
            }
        }
    }

    private static void BuildPresetRow(GameSettingElement row)
    {
        var names = Settings.Presets.Select(p => p.DisplayName).ToArray();
        _shownPreset = Settings.ActiveIndex;
        _shownPresetCount = names.Length;
        row.InitValue(Del<Il2CppSystem.Action<int>>(new Action<int>(i =>
        {
            if (i == Settings.ActiveIndex) return;
            Settings.ActivatePreset(i);
            _pending = 2; // every slider shows the new values
            MelonLogger.Msg($"{Settings.LOG} Difficulty -> {Settings.Active.DisplayName}: {Settings.Describe()}");
        })), Settings.ActiveIndex, new Il2CppStringArray(names), "Difficulty Preset");
    }

    private static float Snap(float v, float min, float max, float step)
    {
        if (step > 0f) v = min + (float)Math.Round((v - min) / step) * step;
        return (float)Math.Round(Math.Clamp(v, min, max), 4);
    }

    private static void Slider(GameSettingElement row, string label, float value, float min, float max, float step,
                               Func<float, string> fmt, Action<float> apply)
    {
        value = Snap(value, min, max, step);
        float last = value;
        row.InitValue(Del<Il2CppSystem.Action<float>>(new Action<float>(raw =>
        {
            float v = Snap(raw, min, max, step);
            try
            {
                // Snap the widget itself, and show a readable value instead of float.ToString().
                if (Math.Abs(row.FloatValue - v) > 0.00001f) row.FloatValue = v;
                var s = row.UISlider;
                if (s != null && Math.Abs(s.value - v) > 0.00001f) s.SetValueWithoutNotify(v);
                if (row.SliderValueText != null) row.SliderValueText.text = fmt(v);
            }
            catch { }
            if (Math.Abs(v - last) < 0.00001f) return; // arrows fire the callback twice
            last = v;
            apply(v); // LiveState notices changed crystal/HP multipliers by itself
        })), value, max, min, label, false);

        // Arrow keys / d-pad: one clean step instead of (max - min) / 100.
        row.AddFloatValue = step;
        row.ReduceFloatValue = -step;
        if (row.SliderValueText != null) row.SliderValueText.text = fmt(value);
    }

    private static void Toggle(GameSettingElement row, string label, bool value, Action<bool> apply)
    {
        row.InitValue(Del<Il2CppSystem.Action<bool>>(new Action<bool>(b => apply(b))), value, label);
    }

    private static void Enum(GameSettingElement row, string label, string[] values, int index, Action<int> apply)
    {
        row.InitValue(Del<Il2CppSystem.Action<int>>(new Action<int>(i => apply(i))), index, new Il2CppStringArray(values), label);
    }

    private static void Locked(GameSettingElement row, string label, string reason)
    {
        row.InitValue(Del<Il2CppSystem.Action<int>>(new Action<int>(_ => { })), 0, new Il2CppStringArray(new[] { reason }), label, false);
    }

    // ------------------------------------------------------------------ info box
    // A box under the rows explains the selected row (label + help text), styled with the
    // rows' own font. It is a child of the settings view, so it disappears with it.

    private static GameObject _box;
    private static Text _boxText;
    private static string _shownHelp;
    private static readonly List<string> _labels = new();

    private static void UpdateInfo()
    {
        // Only while a row has focus: back on the tab column (CurrentMenu 0) the box goes away.
        if (_count == 0 || (int)_view.CurrentMenu == 0) { HideInfo(); return; }
        var rows = _view.SettingElements;
        var cur = _view.CurrentSettingElement;
        string help = null;
        if (cur != null)
            for (int i = 0; i < _count && i < rows.Count && i < _help.Count; i++)
                if (rows[i] != null && rows[i].Pointer == cur.Pointer)
                {
                    help = $"<b>{_labels[i]}</b>\n{_help[i]}";
                    break;
                }
        help ??= "<b>Difficulty Scaling</b>\nDifficulty presets, Elden Ring style backstabs, Blood Moon and Master Mode. " +
                 "Select a row to see what it does.";
        if (help == _shownHelp && _box != null && _box.activeSelf) return;
        _shownHelp = help;
        ShowBox(help);
    }

    private static void HideInfo()
    {
        _shownHelp = null;
        if (_box != null) { try { _box.SetActive(false); } catch { _box = null; } }
    }

    private static void ShowBox(string help)
    {
        try
        {
            var rows = _view.SettingElements;
            var last = rows[Math.Min(_count, rows.Count) - 1];
            if (_box == null)
            {
                var name = rows[0].SettingName;
                _box = new GameObject("DS_InfoBox");
                _box.transform.SetParent(_view.transform, false);
                var rt = _box.AddComponent<RectTransform>();
                rt.pivot = new Vector2(0f, 1f);
                var img = _box.AddComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0.55f);
                img.raycastTarget = false;

                var tgo = new GameObject("Text");
                tgo.transform.SetParent(_box.transform, false);
                var trt = tgo.AddComponent<RectTransform>();
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(18f, 8f); trt.offsetMax = new Vector2(-18f, -8f);
                _boxText = tgo.AddComponent<Text>();
                if (name != null) { _boxText.font = name.font; _boxText.color = name.color; _boxText.fontSize = Math.Max(14, (int)(name.fontSize * 0.8f)); }
                _boxText.alignment = TextAnchor.MiddleLeft;
                _boxText.supportRichText = true;
                _boxText.horizontalOverflow = HorizontalWrapMode.Wrap;
                _boxText.verticalOverflow = VerticalWrapMode.Truncate;
                _boxText.raycastTarget = false;
            }

            // Directly under the last row, same width, about two rows tall.
            var lrt = last.GetComponent<RectTransform>();
            var corners = new Il2CppStructArray<Vector3>(4);
            lrt.GetWorldCorners(corners);
            float rowH = corners[1].y - corners[0].y;
            var box = _box.GetComponent<RectTransform>();
            var scale = _box.transform.lossyScale;
            float sx = Math.Abs(scale.x) < 1e-6f ? 1f : scale.x, sy = Math.Abs(scale.y) < 1e-6f ? 1f : scale.y;
            box.sizeDelta = new Vector2((corners[3].x - corners[0].x) / sx, rowH * 2.6f / sy);
            box.position = new Vector3(corners[0].x, corners[0].y - rowH * 0.35f, corners[0].z);
            _box.transform.SetAsLastSibling();
            _boxText.text = help;
            _box.SetActive(true);
        }
        catch (Exception ex)
        {
            Trace.Write("info box failed: " + ex.Message);
            _box = null;
        }
    }
}
