using Util;

namespace Menu
{
    using UnityEngine;

    /// <summary>
    /// Sends the <see cref="RegisterDropdown"/> form to <c>POST /auth/register</c> and shows the
    /// outcome. Showing and hiding the widget by login state is <see cref="LoginPresenter"/>'s job.
    /// </summary>
    public class RegisterPresenter : MonoBehaviour
    {
        [SerializeField] RegisterDropdown view;

        void OnEnable()  => view.SubmitRequested += OnSubmit;
        void OnDisable() => view.SubmitRequested -= OnSubmit;

        async void OnSubmit(string email, string password, string displayName)
        {
            view.SetBusy(true);
            RegisterResult result = await Services.Auth.RegisterAsync(email, password, displayName);

            if (this == null) return; // widget was destroyed while waiting (e.g. scene change)
            view.SetBusy(false);

            switch (result)
            {
                case RegisterResult.CheckEmail:
                    // Guest scores are never uploaded, and the docs call for discarding them once
                    // a guest registers (the form warns about this before submitting).
                    Services.Scores.DiscardGuestScores();
                    view.ShowSuccess("Check your email to confirm your account, then log in.");
                    break;
                case RegisterResult.InvalidDisplayName:
                    view.ShowError("Display name: 3–16 letters, numbers, or underscores.");
                    break;
                case RegisterResult.DisplayNameUnavailable:
                    view.ShowError("That display name is taken too often. Try another.");
                    break;
                case RegisterResult.InvalidEmail:
                    view.ShowError("Enter a valid email address.");
                    break;
                case RegisterResult.InvalidPassword:
                    view.ShowError("Password must be 12–128 characters.");
                    break;
                case RegisterResult.NetworkError:
                    view.ShowError("Can't reach the server. Check your connection.");
                    break;
                default:
                    view.ShowError("Something went wrong. Try again.");
                    break;
            }
        }
    }
}
