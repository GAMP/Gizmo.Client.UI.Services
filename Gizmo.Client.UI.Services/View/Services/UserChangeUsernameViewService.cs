using Gizmo.Client.UI.Services;
using Gizmo.Client.UI.View.States;
using Gizmo.UI;
using Gizmo.UI.Services;
using Gizmo.UI.View.Services;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gizmo.Client.UI.View.Services
{
    /// <summary>
    /// Offers a user with a username shorter than the minimum to choose a new one after login.
    /// </summary>
    [Register()]
    public sealed class UserChangeUsernameViewService : ValidatingViewStateServiceBase<UserChangeUsernameViewState>
    {
        public UserChangeUsernameViewService(UserChangeUsernameViewState viewState,
            ILogger<UserChangeUsernameViewService> logger,
            IServiceProvider serviceProvider,
            ILocalizationService localizationService,
            IClientDialogService dialogService,
            IUserUsernameService userUsernameService,
            IUserRegistrationService registrationService) : base(viewState, logger, serviceProvider)
        {
            _localizationService = localizationService;
            _dialogService = dialogService;
            _userUsernameService = userUsernameService;
            _registrationService = registrationService;
        }

        private readonly ILocalizationService _localizationService;
        private readonly IClientDialogService _dialogService;
        private readonly IUserUsernameService _userUsernameService;
        private readonly IUserRegistrationService _registrationService;

        public void SetUsername(string value)
        {
            ViewState.Username = value;
            ViewState.ErrorMessage = string.Empty;
            ValidateProperty(() => ViewState.Username);
        }

        /// <summary>
        /// Shows the dialog and waits until it is closed by a change or by "Later".
        /// </summary>
        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                Reset();

                var addDialogResult = await _dialogService.ShowChangeUsernameDialogAsync(cancellationToken);
                if (addDialogResult.Result == AddComponentResultCode.Opened)
                    _ = await addDialogResult.WaitForResultAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Failed to change the username.");
            }
        }

        public async Task SubmitAsync()
        {
            Validate();

            if (ViewState.IsValid != true)
                return;

            ViewState.IsLoading = true;
            ViewState.ErrorMessage = string.Empty;
            ViewState.RaiseChanged();

            try
            {
                var result = await _userUsernameService.ChangeAsync(ViewState.Username);
                if (result == UserUsernameChangeResult.UsernameInUse)
                {
                    //taken after the availability check
                    AddError(() => ViewState.Username, _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_REGISTRATION_VE_USERNAME_IN_USE)));
                    return;
                }

                ViewState.IsComplete = true;
                UpdateDisplayedUsername(ViewState.Username);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Username change error.");
                ViewState.ErrorMessage = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_CHANGE_USERNAME_ERROR_MESSAGE));
            }
            finally
            {
                ViewState.IsLoading = false;
                ViewState.RaiseChanged();
            }
        }

        // the client core keeps the login profile until the next login, the shown name is updated here
        private void UpdateDisplayedUsername(string username)
        {
            var userViewState = ServiceProvider.GetRequiredService<UserViewState>();
            userViewState.Username = username;
            userViewState.RaiseChanged();

            var loginStatusViewState = ServiceProvider.GetRequiredService<UserLoginStatusViewState>();
            loginStatusViewState.Username = username;
            loginStatusViewState.RaiseChanged();
        }

        private void Reset()
        {
            ViewState.Username = string.Empty;
            ViewState.IsComplete = false;
            ViewState.IsLoading = false;
            ViewState.ErrorMessage = string.Empty;

            ResetValidationState();

            ViewState.RaiseChanged();
        }

        protected override void OnValidate(FieldIdentifier fieldIdentifier, ValidationTrigger validationTrigger)
        {
            if (fieldIdentifier.FieldEquals(() => ViewState.Username) && ViewState.Username.Any(char.IsWhiteSpace))
                AddError(() => ViewState.Username, _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_REGISTRATION_VE_WHITE_SPACE_NOT_ALLOWED)));
        }

        protected override async Task<IEnumerable<string>> OnValidateAsync(FieldIdentifier fieldIdentifier, ValidationTrigger validationTrigger, CancellationToken cancellationToken = default)
        {
            if (fieldIdentifier.FieldEquals(() => ViewState.Username) && !string.IsNullOrEmpty(ViewState.Username))
            {
                try
                {
                    if (await _registrationService.UserNameExistAsync(ViewState.Username, cancellationToken))
                        return [_localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_REGISTRATION_VE_USERNAME_IN_USE))];
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Logger.LogError(ex, "Cannot validate username.");
                    return [_localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_REGISTRATION_VE_CANNOT_VALIDATE_USERNAME))];
                }
            }

            return await base.OnValidateAsync(fieldIdentifier, validationTrigger, cancellationToken);
        }
    }
}
