#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// In-game developer menu, opened and closed with a hotkey (<c>`</c>/<c>~</c> by default) in every scene.
/// It creates itself at startup and survives scene loads; nothing needs adding to a scene.
/// Only in the Editor and development builds.
/// </summary>
/// <remarks>
/// The hotkey can be changed from inside the menu and is saved in PlayerPrefs. Escape also closes the menu.
/// The menu draws over everything and blocks clicks to the scene underneath while open.
/// <para>
/// The puzzle date picker sets <see cref="DailyPuzzle.DateOverride"/> and reloads the scene, so seeded
/// games build that date's puzzle. Other dates are practice runs: nothing is recorded. A corner badge
/// shows while a date is set. Price Is Nice always plays today (the server picks it).
/// </para>
/// </remarks>
public class DevMenu : MonoBehaviour
{
    const Key DefaultHotkey = Key.Backquote; // the ~ key
    const string HotkeyPref = "DevMenu.Hotkey";
    const float ConfirmWindow = 3f; // seconds a "click again to confirm" stays armed

    Key hotkey;
    GameObject root;
    const string DateFormat = "yyyy-MM-dd";

    TMP_Text resetLabel, hotkeyLabel, status, dateLabel, badgeLabel;
    GameObject badge;
    DateTime pickedDate;
    float resetArmedUntil = -1f;
    bool rebinding;
    int rebindStartFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("DevMenu");
        DontDestroyOnLoad(go);
        go.AddComponent<DevMenu>();
    }

    void Awake()
    {
        hotkey = (Key)PlayerPrefs.GetInt(HotkeyPref, (int)DefaultHotkey);
        if (hotkey == Key.None || hotkey == Key.Escape) hotkey = DefaultHotkey;
        Build();
        root.SetActive(false);
        RefreshBadge();
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (rebinding)
        {
            ListenForHotkey(kb);
            return;
        }

        if (kb[hotkey].wasPressedThisFrame) SetOpen(!root.activeSelf);
        else if (root.activeSelf && kb.escapeKey.wasPressedThisFrame) SetOpen(false);

        if (resetArmedUntil >= 0f && Time.unscaledTime > resetArmedUntil) DisarmReset();
    }

    void SetOpen(bool open)
    {
        root.SetActive(open);
        if (!open) DisarmReset();
        status.text = "";
        if (open)
        {
            pickedDate = ParseDate(DailyPuzzle.TodayUtc());
            RefreshDateLabel();
        }
    }

    // ---- Puzzle date ----

    void StepDate(int days)
    {
        pickedDate = pickedDate.AddDays(days);
        RefreshDateLabel();
    }

    void OnTodayClicked()
    {
        pickedDate = ParseDate(DailyPuzzle.RealTodayUtc());
        RefreshDateLabel();
    }

    // Games read the date when their scene starts, so reload the current scene to apply it
    void OnLoadDateClicked()
    {
        DailyPuzzle.SetDateOverride(pickedDate.ToString(DateFormat, CultureInfo.InvariantCulture));
        RefreshBadge();
        SetOpen(false);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void RefreshDateLabel()
    {
        string date = pickedDate.ToString(DateFormat, CultureInfo.InvariantCulture);
        int offset = (pickedDate - ParseDate(DailyPuzzle.RealTodayUtc())).Days;
        string when = offset == 0 ? "today" : offset > 0 ? $"+{offset}d" : $"{offset}d";
        dateLabel.text = $"{date}  <size=70%>({when})</size>";
    }

    void RefreshBadge()
    {
        string date = DailyPuzzle.DateOverride;
        badge.SetActive(date != null);
        if (date != null) badgeLabel.text = $"PRACTICE  {date}  ·  scores not saved";
    }

    static DateTime ParseDate(string date) =>
        DateTime.ParseExact(date, DateFormat, CultureInfo.InvariantCulture);

    // First click arms, second click within ConfirmWindow resets (the Editor version asks in a dialog)
    void OnResetClicked()
    {
        if (resetArmedUntil < 0f)
        {
            resetArmedUntil = Time.unscaledTime + ConfirmWindow;
            resetLabel.text = "Click again to confirm";
            status.text = "Clears attempt marks, queued scores and guest scores. Login is kept.";
            return;
        }

        DisarmReset();
        DevCommands.ResetPlayedState();
        status.text = "Played state reset. Server scores are untouched.";
    }

    void DisarmReset()
    {
        resetArmedUntil = -1f;
        resetLabel.text = "Reset Played State";
    }

    void OnHotkeyClicked()
    {
        DisarmReset();
        rebinding = true;
        rebindStartFrame = Time.frameCount; // ignore the Enter/Space that may have pressed the button
        hotkeyLabel.text = "Press a key… (Esc cancels)";
        status.text = "";
    }

    void ListenForHotkey(Keyboard kb)
    {
        if (Time.frameCount == rebindStartFrame) return;
        if (kb.escapeKey.wasPressedThisFrame)
        {
            StopRebinding();
            return;
        }

        foreach (KeyControl key in kb.allKeys)
        {
            if (key == null || !key.wasPressedThisFrame) continue;
            hotkey = key.keyCode;
            PlayerPrefs.SetInt(HotkeyPref, (int)hotkey);
            PlayerPrefs.Save();
            StopRebinding();
            return;
        }
    }

    void StopRebinding()
    {
        rebinding = false;
        hotkeyLabel.text = $"Hotkey: {KeyName(hotkey)}  (change)";
    }

    static string KeyName(Key key) =>
        key == Key.Backquote ? "~" : Keyboard.current != null ? Keyboard.current[key].displayName : key.ToString();

    // ---- UI, built in code so the menu works in every scene without setup ----

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000; // above every game's UI
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        // Full-screen dimmer: also catches clicks so they don't reach the game underneath
        root = new GameObject("Root", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(transform, false);
        Stretch((RectTransform)root.transform);
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panel.transform.SetParent(root.transform, false);
        var panelRect = (RectTransform)panel.transform;
        panelRect.sizeDelta = new Vector2(640, 0); // height fits the contents
        panel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        panel.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.14f, 0.97f);
        var layout = panel.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(32, 32, 28, 28);
        layout.spacing = 18;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        Label(panel.transform, "DEV MENU", 44, FontStyles.Bold, 60);
        resetLabel = Button(panel.transform, "Reset Played State", new Color(0.75f, 0.25f, 0.2f), OnResetClicked);
        status = Label(panel.transform, "", 22, FontStyles.Normal, 60);
        status.color = new Color(1f, 1f, 1f, 0.75f);
        hotkeyLabel = Button(panel.transform, "", Grey, OnHotkeyClicked);
        StopRebinding(); // writes the hotkey label

        Label(panel.transform, "Puzzle date (other dates are practice)", 24, FontStyles.Normal, 36).color = new Color(1f, 1f, 1f, 0.75f);
        Transform dateRow = Row(panel.transform);
        Button(dateRow, "<", Grey, () => StepDate(-1));
        dateLabel = Label(dateRow, "", 32, FontStyles.Bold, 72);
        dateLabel.GetComponent<LayoutElement>().flexibleWidth = 3f;
        Button(dateRow, ">", Grey, () => StepDate(1));
        Transform loadRow = Row(panel.transform);
        Button(loadRow, "Today", Grey, OnTodayClicked);
        Button(loadRow, "Load date", new Color(0.2f, 0.45f, 0.7f), OnLoadDateClicked);

        Button(panel.transform, "Close", Grey, () => SetOpen(false));

        // Corner badge, shown with the menu closed too, so a practice date isn't forgotten
        badge = new GameObject("PracticeBadge", typeof(RectTransform), typeof(Image));
        badge.transform.SetParent(transform, false);
        var badgeRect = (RectTransform)badge.transform;
        badgeRect.anchorMin = badgeRect.anchorMax = badgeRect.pivot = new Vector2(0.5f, 1f);
        badgeRect.sizeDelta = new Vector2(620, 44);
        badgeRect.anchoredPosition = new Vector2(0, -8);
        Image badgeBg = badge.GetComponent<Image>();
        badgeBg.color = new Color(0.75f, 0.25f, 0.2f, 0.9f);
        badgeBg.raycastTarget = false;
        badgeLabel = Label(badge.transform, "", 24, FontStyles.Bold, 44);
        Stretch(badgeLabel.rectTransform);
    }

    static readonly Color Grey = new Color(0.3f, 0.3f, 0.36f);

    static Transform Row(Transform parent)
    {
        var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = 72;
        var row = go.GetComponent<HorizontalLayoutGroup>();
        row.spacing = 12;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = true;
        return go.transform;
    }

    static TMP_Text Label(Transform parent, string text, float size, FontStyles style, float height)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = height;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    static TMP_Text Button(Transform parent, string text, Color color, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = 72;
        go.GetComponent<Image>().color = color;
        var button = go.GetComponent<Button>();
        button.navigation = new Navigation { mode = Navigation.Mode.None }; // keep game arrow keys from moving focus here
        button.onClick.AddListener(onClick);

        TMP_Text label = Label(go.transform, text, 30, FontStyles.Normal, 72);
        Stretch(label.rectTransform);
        return label;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
#endif
