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
/// This class adds a "Difficulty Scaling" tab (a clone of the Audio tab) that does exactly
/// that with its own page, so everything looks, sounds and navigates (mouse, keyboard,
/// controller) like the rest of the menu. A box under the rows explains the selected row.
///
/// Other mods (AI Limit Reforge) add tabs to the same column. Nothing here relies on the
/// other mod's code: navigation is chained over every visible row, and a column with more
/// than 9 rows is drawn tighter (both mods apply the same rule, sharing the game's original
/// spacing via a hidden marker).
/// </summary>
internal static class SettingsTab
{
    private const string TabObjectName = "DS_DifficultyTab";
    private const string TabLabel = "Difficulty Scaling";
    private const string ReforgeRowName = "RF_ReforgeTab_Row"; // AI Limit Reforge's tab: ours goes above it
    private const int RowCount = 12; // the Graphics page uses 12 rows, so the pool and panel fit 12

    /// <summary>Per GameSettingView (title screen and pause menu each have one).</summary>
    private sealed class Ui
    {
        public GameSettingView View;
        public Transform Container;
        public bool UsesLayoutGroup;
        public Button Tab;
        public readonly List<Button> Ours = new();             // every button we added
    }

    private static readonly Dictionary<IntPtr, Ui> _uis = new();
    private static GameSettingView _view;   // view whose page is open
    private static bool _open;              // our page is shown on the right
    private static int _pending;            // 0 nothing, 1 small refresh, 2 rebuild rows
    private static int _count;              // rows used by the page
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
        Patcher.PatchAll(typeof(GameSettingView), "ChangeFunctionsButtonsState", postfix: Patcher.Hook(nameof(ChangeStatePostfix)));
        var closed = Patcher.Hook(nameof(ClosedPostfix));
        Patcher.PatchAll(typeof(GameSettingView), "Hide", postfix: closed, required: false);
        Patcher.PatchAll(typeof(GameSettingView), "CloseView", postfix: closed, required: false);

        Settings.Changed += () => { if (_open) _pending = Math.Max(_pending, 1); };
        Settings.Reloaded += () => { if (_open) _pending = Math.Max(_pending, 2); LiveState.MarkCrystalDirty(); };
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

    private static void ClosedPostfix()
    {
        _open = false;
        HideInfo();
        Settings.Flush();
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
        if (existing != null) { RelinkNavigation(existing); return; } // Show() may have shown or hidden Quit
        var buttons = view.FunctionsButtonList;
        if (buttons == null || buttons.Count < 6) return;
        for (int i = 0; i < buttons.Count; i++)
            if (buttons[i] != null && buttons[i].name == TabObjectName) return; // injected by an older instance

        var template = buttons[4];                         // Audio: present on every platform
        var container = CommonParent(template.transform, buttons[5].transform) ?? template.transform.parent;
        var ui = new Ui { View = view, Container = container, UsesLayoutGroup = container.GetComponent<LayoutGroup>() != null };

        // "Difficulty Scaling" goes just above Quit Game (the last tab), and above Reforge's tab.
        // None of our buttons go into FunctionsButtonList: GameSettingView.Show(showQuit) shows or
        // hides the LAST entry of that list as "Quit Game", so the list must stay as the game built
        // it. Our tab is locked / unlocked with the game's tabs by ChangeStatePostfix instead.
        int originalCount = buttons.Count;
        var quitRow = originalCount > 7 && buttons[7] != null ? RowOf(buttons[7].transform, container) : null;
        var tab = CloneTab(view, template, container, TabObjectName, TabLabel);
        if (tab == null) return;
        var tabRow = RowOf(tab.transform, container);
        if (quitRow != null)
        {
            int at = quitRow.GetSiblingIndex();
            var reforge = container.Find(ReforgeRowName);
            if (reforge != null) at = Math.Min(at, reforge.GetSiblingIndex());
            tabRow.SetSiblingIndex(at);
        }
        if (!ui.UsesLayoutGroup && quitRow != null)
        {
            // No LayoutGroup: take Quit's place and move Quit one step down.
            var q = quitRow.GetComponent<RectTransform>();
            var step = q.anchoredPosition - RowOf(buttons[6].transform, container).GetComponent<RectTransform>().anchoredPosition;
            tabRow.GetComponent<RectTransform>().anchoredPosition = q.anchoredPosition;
            q.anchoredPosition += step;
        }
        tab.onClick.AddListener(Del<UnityAction>(new Action(() => Open(ui))));
        ui.Tab = tab;
        ui.Ours.Add(tab);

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

    // ------------------------------------------------------------------ helpers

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

    // ------------------------------------------------------------------ the tab column
    // The same rules are used by every mod that adds tabs to this column (Difficulty Scaling,
    // AI Limit Reforge), so they work together without knowing each other.

    private const int ColumnCapacity = 9;                   // rows the column fits at the game's spacing
    private const string SpacingMarker = "MOD_ColumnSpacing"; // hidden child: localPosition.x = the game's spacing

    /// <summary>Visible tab rows of the column (the game's, ours and other mods'), top to bottom.</summary>
    private static List<GameObject> TabRows(Transform container)
    {
        var rows = new List<GameObject>();
        for (int i = 0; i < container.childCount; i++)
        {
            var c = container.GetChild(i);
            if (c == null || !c.gameObject.activeSelf) continue;
            if (c.GetComponentInChildren<Button>(false) == null) continue;
            rows.Add(c.gameObject);
        }
        return rows;
    }

    /// <summary>
    /// After the column changed: chain controller up/down over the visible tabs (if the tabs use
    /// explicit navigation) and squeeze the rows together when there are more than fit.
    /// </summary>
    private static void RelinkNavigation(Ui ui)
    {
        var rows = TabRows(ui.Container);
        FitColumn(ui, rows);
        var ordered = rows.Select(r => r.GetComponentInChildren<Button>(false)).Where(b => b != null).ToList();
        if (ordered.Count == 0 || ordered[0].navigation.mode != Navigation.Mode.Explicit) return; // automatic navigation follows layout
        for (int i = 0; i < ordered.Count; i++)
        {
            var nav = ordered[i].navigation;
            nav.selectOnUp = i > 0 ? ordered[i - 1] : null;
            nav.selectOnDown = i < ordered.Count - 1 ? ordered[i + 1] : null;
            ordered[i].navigation = nav;
        }
    }

    private static void FitColumn(Ui ui, List<GameObject> rows)
    {
        try
        {
            var group = ui.Container.GetComponent<HorizontalOrVerticalLayoutGroup>();
            if (group == null || rows.Count == 0) return;
            var marker = ui.Container.Find(SpacingMarker);
            if (marker == null)
            {
                var go = new GameObject(SpacingMarker);
                go.SetActive(false); // inactive: the LayoutGroup ignores it
                go.transform.SetParent(ui.Container, false);
                go.transform.localPosition = new Vector3(group.spacing, 0f, 0f);
                marker = go.transform;
            }
            float baseSpacing = marker.localPosition.x;
            float h = rows[0].GetComponent<RectTransform>()?.rect.height ?? 0f;
            float spacing = baseSpacing;
            if (rows.Count > ColumnCapacity && h > 0f)
            {
                float room = ColumnCapacity * h + (ColumnCapacity - 1) * baseSpacing;
                spacing = Math.Max(0f, (room - rows.Count * h) / (rows.Count - 1));
            }
            if (Math.Abs(group.spacing - spacing) > 0.01f) group.spacing = spacing;
        }
        catch (Exception ex) { Trace.Write("column fit failed: " + ex.Message); }
    }

    // ------------------------------------------------------------------ page

    private static void Open(Ui ui)
    {
        try
        {
            var view = ui.View;
            _view = view;
            var rows = EnsureRows(view, RowCount);
            if (rows == null) return;

            BuildAll(rows);

            // Square / "Restore to Default Settings" resets the selected difficulty.
            view._ResetAction = Del<Il2CppSystem.Action>(new Action(() => { Settings.ResetActive(); _pending = 2; }));

            view.OnFunctionButtonClick(_count, false);
            view.CurrentFunctionsButton = ui.Tab; // Cancel from the rows returns to our tab
            _open = true;
            _shownHelp = null;
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"{Settings.LOG} Difficulty Scaling page failed: {ex}");
        }
    }

    /// <summary>Called every frame: info box and deferred refreshes (never rebuild rows inside a widget callback).</summary>
    public static void Tick()
    {
        if (_open && _view != null)
        {
            try
            {
                if (!_view.gameObject.activeInHierarchy) _open = false;
                else UpdateInfo();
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
            else if (_shownPreset != Settings.ActiveIndex || _shownPresetCount != Settings.Presets.Count)
                BuildPresetRow(rows[1]); // e.g. a slider edit switched a built-in preset to Custom
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} page refresh: {ex.Message}");
        }
    }

    private static void BuildAll(Il2CppSystem.Collections.Generic.List<GameSettingElement> rows)
    {
        _help.Clear();
        int r = 0;
        GameSettingElement Next(string help) { _help.Add(help); return rows[r++]; }

        Toggle(Next("Scales damage, defense, max HP, crystals and fall damage with the selected difficulty. " +
                    "Off = base game values everywhere, whatever difficulty is selected."),
               "Difficulty Scaling", Settings.Enabled, Settings.SetEnabled);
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
        Toggle(Next("Verbose logging in the MelonLoader console and UserData/DifficultyScaling.log, for bug reports."), "Debug Logging", Settings.Debug, Settings.SetDebug);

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
        help ??= "<b>Difficulty Scaling</b>\nDifficulty presets and multipliers. Select a row to see what it does.";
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
