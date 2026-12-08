using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Drop-down registration form: display name, email, password, confirm password. Checks the server's rules
/// locally for quick feedback, then raises <see cref="SubmitRequested"/>; the server stays the
/// authority. Mirrors <see cref="LoginDropdown"/>.
/// </summary>
public class RegisterDropdown : MonoBehaviour
{
    // Same rules as the server (POST /auth/register).
    static readonly Regex DisplayNamePattern = new("^[A-Za-z0-9_]{3,16}$");
    const int MinPasswordLength = 12;
    const int MaxPasswordLength = 128;

    const string GuestWarning =
        "Creating an account deletes the scores you've played as a guest on this device.";

    [SerializeField] Button toggleButton;
    [SerializeField] RectTransform panel;
    [SerializeField] RectTransform content;
    [SerializeField] TMP_InputField displayNameField;
    [SerializeField] TMP_InputField emailField;
    [SerializeField] TMP_InputField passwordField;
    [SerializeField] TMP_InputField confirmPasswordField;
    [SerializeField] TMP_Text errorText;
    [Tooltip("Shows the guest-score warning, then the check-your-email message after success.")]
    [SerializeField] TMP_Text noticeText;
    [SerializeField] Button submitButton;
    [SerializeField] float duration = 0.2f;

    /// <summary>Raised with (email, password, displayName) once the local checks pass.</summary>
    public event Action<string, string, string> SubmitRequested;

    CanvasGroup group;
    Coroutine anim;
    bool open;

    void Awake()
    {
        group = panel.GetComponent<CanvasGroup>();
        emailField.contentType = TMP_InputField.ContentType.EmailAddress; // email keyboard on mobile
        passwordField.contentType = TMP_InputField.ContentType.Password; // mask input as asterisks
        confirmPasswordField.contentType = TMP_InputField.ContentType.Password;
        toggleButton.onClick.AddListener(Toggle);
        submitButton.onClick.AddListener(Submit);
        displayNameField.onSubmit.AddListener(_ => Focus(emailField));
        emailField.onSubmit.AddListener(_ => Focus(passwordField));
        passwordField.onSubmit.AddListener(_ => Focus(confirmPasswordField));
        confirmPasswordField.onSubmit.AddListener(_ => Submit());

        noticeText.text = GuestWarning;
        SetHeight(0f);
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
    }

    void Update()
    {
        if (!open) return;
#if ENABLE_INPUT_SYSTEM
        bool tab = Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
#else
        bool tab = Input.GetKeyDown(KeyCode.Tab);
#endif
        if (!tab) return;

        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == displayNameField.gameObject) Focus(emailField);
        else if (selected == emailField.gameObject) Focus(passwordField);
        else if (selected == passwordField.gameObject) Focus(confirmPasswordField);
        else if (selected == confirmPasswordField.gameObject) Focus(displayNameField);
    }

    public void Toggle() => SetOpen(!open);

    // Hidden (LoginPresenter hides this widget on login): close instantly, so it comes back
    // closed instead of frozen mid-animation. Unity has already stopped the coroutine.
    void OnDisable()
    {
        if (group == null) return; // scene unloading: the panel may already be destroyed
        anim = null;
        open = false;
        SetHeight(0f);
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
    }

    public void SetOpen(bool value)
    {
        if (!isActiveAndEnabled) return; // can't animate while hidden; OnDisable left it closed
        open = value;
        if (anim != null) StopCoroutine(anim);
        anim = StartCoroutine(Animate(value));
    }

    IEnumerator Animate(bool opening)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float startH = panel.sizeDelta.y;
        float endH = opening ? LayoutUtility.GetPreferredHeight(content) : 0f;
        float startA = group.alpha;
        float endA = opening ? 1f : 0f;

        if (!opening) group.interactable = group.blocksRaycasts = false;

        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / duration)
        {
            float e = 1f - Mathf.Pow(1f - t, 3f); // ease-out cubic
            SetHeight(Mathf.Lerp(startH, endH, e));
            group.alpha = Mathf.Lerp(startA, endA, e);
            yield return null;
        }

        SetHeight(endH);
        group.alpha = endA;

        if (opening)
        {
            group.interactable = group.blocksRaycasts = true;
            Focus(displayNameField);
        }
        anim = null;
    }

    void Submit()
    {
        string displayName = displayNameField.text.Trim();
        string email = emailField.text.Trim();
        string password = passwordField.text;
        int passwordLength = password.Length - password.Count(char.IsLowSurrogate); // code points, as the server counts

        if (!DisplayNamePattern.IsMatch(displayName))
            ShowError("Display name: 3–16 letters, numbers, or underscores.");
        else if (email.Length == 0 || !email.Contains('@'))
            ShowError("Enter a valid email address.");
        else if (passwordLength < MinPasswordLength || passwordLength > MaxPasswordLength)
            ShowError($"Password must be {MinPasswordLength}–{MaxPasswordLength} characters.");
        else if (confirmPasswordField.text != password)
            ShowError("Passwords don't match.");
        else
        {
            ShowError("");
            passwordField.text = confirmPasswordField.text = ""; // don't leave the password sitting in the fields
            SubmitRequested?.Invoke(email, password, displayName);
        }
    }

    public void ShowError(string message)
    {
        noticeText.gameObject.SetActive(false);
        errorText.text = message;
        // Height changed (error appeared/disappeared): resize to fit if open
        if (open && anim == null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            SetHeight(LayoutUtility.GetPreferredHeight(content));
        }
    }

    /// <summary>Clears the form and replaces the guest warning with <paramref name="message"/>.</summary>
    public void ShowSuccess(string message)
    {
        displayNameField.text = emailField.text = passwordField.text = confirmPasswordField.text = "";
        ShowError("");
        noticeText.gameObject.SetActive(true);
        noticeText.text = message;
    }

    void Focus(TMP_InputField field)
    {
        field.Select();
        field.ActivateInputField();
    }

    void SetHeight(float h) => panel.sizeDelta = new Vector2(panel.sizeDelta.x, h);

    public void SetBusy(bool busy)
    {
        submitButton.interactable = !busy;
        displayNameField.interactable = !busy;
        emailField.interactable = !busy;
        passwordField.interactable = !busy;
        confirmPasswordField.interactable = !busy;
    }
}
