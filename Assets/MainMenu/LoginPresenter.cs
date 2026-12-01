using UnityEngine.UI;
using Util;

namespace Menu
{
    using UnityEngine;

    public class LoginPresenter : MonoBehaviour
    {
        [SerializeField] LoginDropdown view;
        [SerializeField] GameObject loginWidget;
        [SerializeField] GameObject logoutWidget;
        [Tooltip("Optional. Shown with the login widget, hidden while logged in.")]
        [SerializeField] GameObject registerWidget;
        [SerializeField] Button logoutButton;

        void Awake() => logoutButton.onClick.AddListener(OnLogoutClicked);

        void OnEnable()
        {
            view.SubmitRequested += OnSubmit;
            Services.Auth.SessionChanged += OnSessionChanged;
            Apply(Services.Auth.IsLoggedIn); // initial state; a pending restore updates it via the event
        }

        void OnDisable()
        {
            view.SubmitRequested -= OnSubmit;
            Services.Auth.SessionChanged -= OnSessionChanged;
        }

        void OnSessionChanged(Session session) => Apply(session != null);

        void Apply(bool loggedIn)
        {
            loginWidget.SetActive(!loggedIn);
            logoutWidget.SetActive(loggedIn);
            if (registerWidget != null) registerWidget.SetActive(!loggedIn);
        }

        async void OnLogoutClicked()
        {
            logoutButton.interactable = false;
            await Services.Auth.LogoutAsync();
            if (this == null) return;
            logoutButton.interactable = true;
        }
        async void OnSubmit(string email, string password)
        {
            view.SetBusy(true);
            LoginResult result = await Services.Auth.LoginAsync(email, password);

            if (this == null) return; // widget was destroyed while waiting (e.g. scene change)
            view.SetBusy(false);

            switch (result)
            {
                case LoginResult.Success:
                    view.ShowError("");
                    view.SetOpen(false);
                    break;
                case LoginResult.InvalidCredentials:
                    view.ShowError("Wrong email or password.");
                    break;
                case LoginResult.NetworkError:
                    view.ShowError("Can't reach the server. Check your connection.");
                    break;
                default:
                    view.ShowError("Something went wrong. Try again.");
                    break;
            }
        }
    }
}