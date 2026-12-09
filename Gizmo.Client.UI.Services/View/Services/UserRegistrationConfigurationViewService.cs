using Gizmo.Client;
using Gizmo.Client.Options;
using Gizmo.Client.UI.Services;
using Gizmo.Client.UI.View.States;
using Gizmo.UI.View.Services;
using Gizmo.UI.View.States;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gizmo.Client.UI.View.Services
{
    /// <summary>
    /// Sign up configuration view state service.
    /// </summary>
    [Register()]
    public sealed class UserRegistrationConfigurationViewService : ViewStateServiceBase<UserRegistrationConfigurationViewState>
    {
        public UserRegistrationConfigurationViewService(UserRegistrationConfigurationViewState viewState,
            IGizmoClient gizmoClient,
            IOptions<UserLoginOptions> userLoginOptions,
            IUserRegistrationService registrationService,
            ILogger<UserRegistrationConfigurationViewService> logger,
            IServiceProvider serviceProvider)
            : base(viewState, logger, serviceProvider)
        {
            _gizmoClient = gizmoClient;
            _userLoginOptions = userLoginOptions;
            _registrationService = registrationService;
        }

        private readonly IGizmoClient _gizmoClient;
        private readonly IOptions<UserLoginOptions> _userLoginOptions;
        private readonly IUserRegistrationService _registrationService;

        protected override async Task OnInitializing(CancellationToken ct)
        {
            var userLoginOptions = _userLoginOptions.Value;

            ViewState.IsDirectEnabled = userLoginOptions.IsDirectRegistrationEnabled;
            ViewState.IsPasswordRecoveryEnabled = userLoginOptions.IsPasswordRecoveryEnabled;

            try
            {
                //If there is no default user group this will fail.
                await _gizmoClient.UserGroupDefaultRequiredInfoGetAsync(ct).ConfigureAwait(false);

                var isEnabled = userLoginOptions.IsRegistrationEnabled;

                //Verified registration cannot start without at least one verification method.
                if (isEnabled && !userLoginOptions.IsDirectRegistrationEnabled)
                {
                    var methods = await _registrationService.GetMethodsAsync(ct).ConfigureAwait(false);
                    isEnabled = methods.Count > 0;
                }

                ViewState.IsEnabled = isEnabled;
            }
            catch (Exception ex)
            {
                ViewState.IsEnabled = false;
                Logger.LogError(ex, "Could not determine if registration is enabled.");
            }
        }
    }
}
