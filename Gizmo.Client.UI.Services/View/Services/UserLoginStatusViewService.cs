using System.Runtime.CompilerServices;
using System.Threading;
using Gizmo.Client.Options;
using Gizmo.Client.UI.Services;
using Gizmo.Client.UI.View.States;
using Gizmo.UI;
using Gizmo.UI.Services;
using Gizmo.UI.View.Services;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gizmo.Client.UI.View.Services
{
    [Register()]
    public sealed class UserLoginStatusViewService : ViewStateServiceBase<UserLoginStatusViewState>
    {
        public UserLoginStatusViewService(UserLoginStatusViewState viewState,
            IGizmoClient gizmoClient,
            IUserPendingAgreementsService userPendingAgreementsService,
            GlobalCancellationService globalCancellationService,
            ILogger<UserLoginStatusViewService> logger,
            IServiceProvider serviceProvider,
            IClientDialogService dialogService,
            UserChangePasswordViewService userChangePasswordViewService,
            UserChangeProfileViewService userChangeProfileViewService,
            UserChangeUsernameViewService userChangeUsernameViewService,
            IOptions<ClientHomeOptions> clientHomeOptions,
            IUICompositionService uICompositionService,
            ILocalizationService localizationService) : base(viewState, logger, serviceProvider)
        {
            _gizmoClient = gizmoClient;
            _localizationService = localizationService;
            _userPendingAgreementsService = userPendingAgreementsService;
            _globalCancellationService = globalCancellationService;
            _userChangePasswordViewService = userChangePasswordViewService;
            _userChangeProfileViewService = userChangeProfileViewService;
            _userChangeUsernameViewService = userChangeUsernameViewService;
            _dialogService = dialogService;
            _clientHomeOptions = clientHomeOptions;
            _uICompositionService = uICompositionService;
        }

        private readonly IGizmoClient _gizmoClient;
        private readonly IUserPendingAgreementsService _userPendingAgreementsService;
        private readonly GlobalCancellationService _globalCancellationService;
        private readonly UserChangePasswordViewService _userChangePasswordViewService;
        private readonly UserChangeProfileViewService _userChangeProfileViewService;
        private readonly UserChangeUsernameViewService _userChangeUsernameViewService;
        private readonly IClientDialogService _dialogService;
        private readonly IOptions<ClientHomeOptions> _clientHomeOptions;
        private readonly IUICompositionService _uICompositionService;
        private readonly ILocalizationService _localizationService;

        private const int USERNAME_MIN_LENGTH = 3;

        private bool _isLoggedIn = false;
        private CancellationTokenSource? _agreementSessionCancellation;

        protected override Task OnInitializing(CancellationToken ct)
        {
            _gizmoClient.LoginStateChange += OnUserLoginStateChange;

            return base.OnInitializing(ct);
        }

        protected override void OnDisposing(bool isDisposing)
        {
            base.OnDisposing(isDisposing);

            _gizmoClient.LoginStateChange -= OnUserLoginStateChange;
            ReplaceAgreementSessionCancellation(null);
        }

        /// <summary>
        /// Loads the pending agreements, offering a retry while loading fails.
        /// </summary>
        /// <returns>The agreements, or null when the user canceled the retry.</returns>
        private async Task<IReadOnlyList<PendingAgreement>?> GetPendingAgreementsAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                try
                {
                    return await _userPendingAgreementsService.GetPendingAsync(cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    Logger.LogError(ex, "Loading pending user agreements failed.");
                }

                var addDialogResult = await _dialogService.ShowAlertDialogAsync(
                    _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_GEN_AN_ERROR_HAS_OCCURRED)),
                    _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_USER_AGREEMENT_LOAD_ERROR_MESSAGE)),
                    AlertDialogButtons.RetryCancel, AlertTypes.Danger, cancellationToken);

                if (cancellationToken.IsCancellationRequested)
                {
                    addDialogResult.Controller?.Dismiss();
                    return null;
                }

                if (addDialogResult.Result != AddComponentResultCode.Opened)
                    return null;

                var dialogResult = await addDialogResult.WaitForResultAsync(cancellationToken);
                if (addDialogResult.Result != AddComponentResultCode.Ok || dialogResult?.Button != AlertDialogResultButton.Retry)
                    return null;
            }
        }

        private void ReplaceAgreementSessionCancellation(CancellationTokenSource? sessionCancellation)
        {
            using var previousSession = Interlocked.Exchange(ref _agreementSessionCancellation, sessionCancellation);
            previousSession?.Cancel();
        }

        private async void OnUserLoginStateChange(object? sender, UserLoginStateChangeEventArgs e)
        {
            var agreementCancellationToken = CancellationToken.None;
            if (e.State == LoginState.LoginCompleted)
            {
                var sessionCancellation = _globalCancellationService.GetLinkedTokenSource(CancellationToken.None);
                agreementCancellationToken = sessionCancellation.Token;
                ReplaceAgreementSessionCancellation(sessionCancellation);
            }
            else if (e.State is LoginState.LoggingIn or LoginState.LoggingOut or LoginState.LoggedOut)
            {
                ReplaceAgreementSessionCancellation(null);
            }

            switch (e.State)
            {
                case LoginState.LoginCompleted: // use login completed so the ui will only be unblocked when all login procedures have finished
                    ViewState.IsLoggedIn = true;
                    ViewState.Username = e.UserProfile?.UserName;
                    break;
                default:
                    ViewState.IsLoggedIn = false;
                    ViewState.Username = null;
                    break;
            }

            switch (e.State)
            {
                case LoginState.LoginCompleted:
                    _isLoggedIn = true;
                    break;
                case LoginState.LoggingOut:
                    _isLoggedIn = false;
                    break;
                default: break;
            }

            switch (e.State)
            {
                case LoginState.LoginCompleted:
                    NavigateToAuthenticatedLanding();
                    break;
                case LoginState.LoggingOut:
                    NavigationService.NavigateTo(ClientRoutes.LoginRoute);
                    break;
                default:
                    break;
            }

            try
            {
                if (e.State == LoginState.LoginCompleted)
                {
                    var hostReservationViewService = ServiceProvider.GetRequiredService<HostReservationViewService>();
                    if (hostReservationViewService.ViewState.ReservationId.HasValue && hostReservationViewService.ViewState.ReservationNotificationTimeReached)
                    {
                        await hostReservationViewService.ShowDialog();
                    }

                    //get all current outstanding user agreements
                    //the result will contain all unacepted or always showing agreements
                    agreementCancellationToken.ThrowIfCancellationRequested();
                    var userAgreements = await GetPendingAgreementsAsync(agreementCancellationToken);
                    agreementCancellationToken.ThrowIfCancellationRequested();

                    if (userAgreements == null)
                    {
                        //the agreements could not be loaded and the user did not retry, the session cannot continue without them
                        await _gizmoClient.UserLogoutAsync();
                        return;
                    }

                    if (userAgreements.Count > 0)
                    {
                        try
                        {
                            foreach (var userAgreement in userAgreements)
                            {
                                agreementCancellationToken.ThrowIfCancellationRequested();
                                bool agreementPassed = false;

                                //show user agreement to the user
                                var addDialogResult = await _dialogService.ShowUserAgreementDialogAsync(new UserAgreementDialogParameters()
                                {
                                    Name = userAgreement.Name,
                                    Agreement = userAgreement.Agreement,
                                    IsRejectable = userAgreement.IsRejectable
                                }, cancellationToken: agreementCancellationToken);

                                if (agreementCancellationToken.IsCancellationRequested)
                                {
                                    addDialogResult.Controller?.Dismiss();
                                    return;
                                }

                                if (addDialogResult.Result == AddComponentResultCode.Opened)
                                {
                                    //wait for the agreement acceptance result
                                    var agreementDialogResult = await addDialogResult.WaitForResultAsync(agreementCancellationToken);
                                    agreementCancellationToken.ThrowIfCancellationRequested();

                                    if (addDialogResult.Result == AddComponentResultCode.Ok)
                                    {
                                        if (agreementDialogResult?.Accepted == true)
                                        {
                                            //user accepted the agreement
                                            agreementPassed = true;

                                            //if agreement does not ignore state we need to accept it
                                            //this will cause agreement not to show up again for the current user
                                            if (!userAgreement.IgnoreState)
                                            {
                                                await _userPendingAgreementsService.AcceptAsync(userAgreement.Id, agreementCancellationToken);
                                                agreementCancellationToken.ThrowIfCancellationRequested();
                                            }
                                        }
                                        else
                                        {
                                            //agreement will be considered passed only if its not rejectable
                                            agreementPassed = userAgreement.IsRejectable;
                                        }
                                    }
                                    else if (addDialogResult.Result == AddComponentResultCode.Dismissed)
                                    {
                                        //agreement will be considered passed only if its not rejectable
                                        agreementPassed = userAgreement.IsRejectable;
                                    }
                                    else if (addDialogResult.Result == AddComponentResultCode.Canceled)
                                    {
                                        //dialog was canceled, this will only happen if global cancellation was initiated (logout)
                                        //we should not proceed with anything else
                                        return;
                                    }

                                    if(!agreementPassed)
                                    {
                                        //if user dismisses the agreement and its not allowed by agreement configuration
                                        //we need to log out the user
                                        await _gizmoClient.UserLogoutAsync();
                                        return;
                                    }
                                }
                            }
                        }
                        catch
                        {
                            throw;
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (agreementCancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Processing user agreements during user login failed.");
            }

            if (agreementCancellationToken.IsCancellationRequested)
                return;

            try
            {
                if (e.State == LoginState.LoginCompleted && e.IsUserPasswordRequired)
                {
                    await _userChangePasswordViewService.StartAsync(false, false);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "User password update failed during login process.");
            }

            try
            {
                if (e.State == LoginState.LoginCompleted && e.IsUserInfoRequired)
                {
                    await _userChangeProfileViewService.StartAsync();
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "User profile update failed during login process.");
            }

            try
            {
                //usernames shorter than the minimum were allowed before, the user is offered a new one on every login
                if (e.State == LoginState.LoginCompleted
                    && e.UserProfile?.IsGuest == false
                    && (e.UserProfile.UserName?.Length ?? 0) < USERNAME_MIN_LENGTH)
                {
                    await _userChangeUsernameViewService.StartAsync();
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "User username change failed during login process.");
            }
        }

        protected override Task OnLocationChanged(object? sender, LocationChangedEventArgs e)
        {
            try
            {
                //TODO temprary fix, we need to fix the mouse buttons problem
                //base url must come from the current navigation manager, the host origin differs between hosts
                //(wpf client serves the ui from https://0.0.0.1/), a hardcoded origin never matches there
                if (_isLoggedIn && e.Location == NavigationService.GetBaseUri())
                {
                    NavigateToAuthenticatedLanding();
                }
                else if (!_isLoggedIn && IsLoggedInRoute(e.Location))
                {
                    NavigationService.NavigateTo(ClientRoutes.LoginRoute);
                }
            }
            catch (Exception ex)
            {
                Logger.LogCritical(ex, "Error handling location change.");
            }

            return base.OnLocationChanged(sender, e);
        }

        private void NavigateToAuthenticatedLanding()
        {
            var firstCustomModule = _uICompositionService.PageModules
                .Where(a => a.DisplayOrder < 0)
                .OrderBy(a => a.DisplayOrder)
                .FirstOrDefault();

            if (firstCustomModule != null)
            {
                NavigationService.NavigateTo(firstCustomModule.DefaultRoute);
                return;
            }

            if (!_clientHomeOptions.Value.Disabled)
            {
                NavigationService.NavigateTo(ClientRoutes.HomeRoute);
                return;
            }

            NavigationService.NavigateTo(ClientRoutes.ApplicationsRoute);
        }

        private bool IsLoggedInRoute(string routeName)
        {
            if (!Uri.TryCreate(routeName, UriKind.Absolute, out var uri))
                return false;

            if (string.IsNullOrWhiteSpace(uri.AbsolutePath))
                return false;

            if (uri.AbsolutePath == ClientRoutes.HomeRoute ||
                uri.AbsolutePath == ClientRoutes.ApplicationsRoute ||
                uri.AbsolutePath == ClientRoutes.ApplicationDetailsRoute ||
                uri.AbsolutePath == ClientRoutes.ShopRoute ||
                uri.AbsolutePath == ClientRoutes.ProductDetailsRoute ||
                uri.AbsolutePath == ClientRoutes.UserProfileRoute ||
                uri.AbsolutePath == ClientRoutes.UserDepositsRoute ||
                uri.AbsolutePath == ClientRoutes.UserProductsRoute ||
                uri.AbsolutePath == ClientRoutes.UserPurchasesRoute ||
                uri.AbsolutePath == ClientRoutes.UserLadderRoute ||
                uri.AbsolutePath == ClientRoutes.UserAchievementsRoute ||
                uri.AbsolutePath == ClientRoutes.UserChallengesRoute ||
                uri.AbsolutePath == ClientRoutes.UserSettingsRoute ||
                _uICompositionService.PageModules.Where(a => a.DefaultRoute.Equals(uri.AbsolutePath)).Count() > 0
                )
                return true;

            return false;
        }
    }
}
