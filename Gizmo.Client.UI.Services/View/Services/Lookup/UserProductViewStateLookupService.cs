using Gizmo.Client.UI.View.States;
using Gizmo.UI.Services;
using Gizmo.UI.View.Services;
using Gizmo.Web.Api.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gizmo.Client.UI.View.Services
{
    [Register]
    public sealed class UserProductViewStateLookupService : ViewStateLookupServiceBase<int, UserProductViewState>
    {
        private readonly IGizmoClient _gizmoClient;
        private readonly ILocalizationService _localizationService;
        private readonly HostGroupViewState _hostGroupViewState;
        private readonly SemaphoreSlim _disallowedRefreshLock = new(1);
        private Timer? _disallowedRefreshTimer;
        private int _catalogSyncMinute = -1;
        private const int PRODUCT_DISALLOWED_REFFRESH_INTERVAL = 1000;

        public UserProductViewStateLookupService(
            IGizmoClient gizmoClient,
            ILocalizationService localizationService,
            ILogger<UserProductViewStateLookupService> logger,
            IServiceProvider serviceProvider,
            HostGroupViewState hostGroupViewState) : base(logger, serviceProvider)
        {
            _gizmoClient = gizmoClient;
            _localizationService = localizationService;
            _hostGroupViewState = hostGroupViewState;
        }

        private async void OnUserLoginStateChange(object? sender, UserLoginStateChangeEventArgs e)
        {
            try
            {
                if (e.State == LoginState.LoggedOut)
                {
                    await ResetInitialization(default);
                    _disallowedRefreshTimer?.Change(Timeout.Infinite, Timeout.Infinite);
                }
                else if (e.State == LoginState.LoginCompleted)
                {
                    StartCatalogRefreshTimer();
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error handling user state change.");
            }
        }

        private void StartCatalogRefreshTimer()
        {
            _catalogSyncMinute = DateTime.Now.Minute;
            _disallowedRefreshTimer ??= new Timer(ProductDisallowedRefreshCallback);
            _disallowedRefreshTimer.Change(PRODUCT_DISALLOWED_REFFRESH_INTERVAL, PRODUCT_DISALLOWED_REFFRESH_INTERVAL);
        }

        private async Task ReloadCatalogAsync(CancellationToken cancellationToken = default)
        {
            var clientResult = await _gizmoClient.UserProductsGetAsync(new() { Pagination = new() { Limit = -1 } }, cancellationToken);
            var data = clientResult.Data.ToDictionary(key => key.Id, value => Map(value));
            await ReplaceInitializedDataAsync(data, cancellationToken);
        }

        private async void OnProductChange(object? sender, ProductChangeEventArgs e)
        {
            try
            {
                await ReloadCatalogAsync();
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error handling product change.");
            }
        }

        #region OVERRIDED FUNCTIONS
        protected override Task OnInitializing(CancellationToken ct)
        {
            _gizmoClient.LoginStateChange += OnUserLoginStateChange;
            _gizmoClient.ProductChange += OnProductChange;
            if (_gizmoClient.IsUserLoggedIn)
                StartCatalogRefreshTimer();
            return base.OnInitializing(ct);
        }
        protected override void OnDisposing(bool isDisposing)
        {
            _gizmoClient.LoginStateChange -= OnUserLoginStateChange;
            _gizmoClient.ProductChange -= OnProductChange;
            base.OnDisposing(isDisposing);
        }
        protected override async Task<IDictionary<int, UserProductViewState>> DataInitializeAsync(CancellationToken cToken)
        {
            var clientResult = await _gizmoClient.UserProductsGetAsync(new() { Pagination = new() { Limit = -1 } }, cToken);

            return clientResult.Data.ToDictionary(key => key.Id, value => Map(value));
        }
        protected override async ValueTask<UserProductViewState> CreateViewStateAsync(int key, CancellationToken cToken = default)
        {
            var clientResult = await _gizmoClient.UserProductGetAsync(key, cToken);

            return clientResult is null ? CreateDefaultViewState(key) : Map(clientResult);
        }
        protected override async ValueTask<UserProductViewState> UpdateViewStateAsync(int key, UserProductViewState viewState, CancellationToken cToken = default)
        {
            var clientResult = await _gizmoClient.UserProductGetAsync(viewState.Id, cToken);

            return clientResult is null ? viewState : Map(clientResult, viewState);
        }
        protected override UserProductViewState CreateDefaultViewState(int key)
        {
            var defaultState = ServiceProvider.GetRequiredService<UserProductViewState>();

            defaultState.Id = key;

            defaultState.Name = "Default name";

            return defaultState;
        }
        #endregion

        #region PRIVATE FUNCTIONS
        private void RefreshProductAvailability(UserProductViewState product)
        {
            // Specific reasons first so the user sees the most actionable message.
            if (product.IsRestrictedForGuest)
            {
                product.DisallowPurchase = true;
                product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_FOR_GUEST));
                return;
            }

            if (product.IsRestrictedForUserGroup)
            {
                product.DisallowPurchase = true;
                product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_FOR_USER_GROUP));
                return;
            }

            if (product.IsRestrictedForBranch)
            {
                product.DisallowPurchase = true;
                product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_AT_THIS_LOCATION));
                return;
            }

            if (product.OrderOptions.HasFlag(OrderOptionType.DisallowAllowOrder) ||
                product.OrderOptions.HasFlag(OrderOptionType.RestrictSale))
            {
                product.DisallowPurchase = true;
                product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_FOR_PURCHASE));
                return;
            }

            if (product.IsDeleted)
            {
                product.DisallowPurchase = true;
                product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE));
                return;
            }

            if (_hostGroupViewState.HostGroupId.HasValue)
            {
                if (product.HiddenHostGroups.Contains(_hostGroupViewState.HostGroupId.Value))
                {
                    product.DisallowPurchase = true;
                    product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_ON_THIS_HOST));

                    return;
                }
            }

            if (product.PurchaseAvailability != null)
            {
                DateTime? lastTimeRangeEnd = null;

                if (product.PurchaseAvailability.DateRange && product.PurchaseAvailability.EndDate.HasValue && product.PurchaseAvailability.TimeRange)
                {
                    int days = 6;
                    if (product.PurchaseAvailability.StartDate.HasValue)
                    {
                        days = Math.Min((int)product.PurchaseAvailability.EndDate.Value.Subtract(product.PurchaseAvailability.StartDate.Value).TotalDays, days); //TODO: AAA REVIEW
                    }
                    for (int i = 0; i < days; i++)
                    {
                        var date = product.PurchaseAvailability.EndDate.Value.AddDays(i * -1);
                        var lastEndDate = product.PurchaseAvailability.DaysAvailable.Where(a => a.Day == date.DayOfWeek).FirstOrDefault();
                        if (lastEndDate != null && lastEndDate.DayTimesAvailable != null)
                        {
                            var lastEndSecond = lastEndDate.DayTimesAvailable.OrderByDescending(a => a.EndSecond).Select(a => a.EndSecond).FirstOrDefault();
                            TimeSpan endTimeSpan = TimeSpan.FromSeconds(lastEndSecond);
                            lastTimeRangeEnd = new DateTime(date.Year, date.Month, date.Day, endTimeSpan.Hours, endTimeSpan.Minutes, endTimeSpan.Seconds);
                            break;
                        }
                    }
                }

                bool expired = (product.PurchaseAvailability.EndDate.HasValue && product.PurchaseAvailability.EndDate.Value.AddDays(1) < DateTime.Now) || (lastTimeRangeEnd.HasValue && lastTimeRangeEnd.Value < DateTime.Now);

                if (product.PurchaseAvailability.DateRange &&
                    ((product.PurchaseAvailability.StartDate.HasValue && product.PurchaseAvailability.StartDate.Value > DateTime.Now) ||
                    expired))
                {
                    if (product.PurchaseAvailability.StartDate.HasValue && product.PurchaseAvailability.StartDate.Value > DateTime.Now)
                    {
                        product.DisallowPurchase = true;
                        product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_YET_AVAILABLE));
                    }
                    else if (expired)
                    {
                        product.DisallowPurchase = true;
                        product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_NOT_AVAILABLE_ANYMORE));
                    }
                }
                else if (product.PurchaseAvailability.DaysAvailable.Count() > 0)
                {
                    product.DisallowPurchase = true;
                    product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_CURRENTLY_NOT_AVAILABLE));

                    var today = product.PurchaseAvailability.DaysAvailable.Where(a => a.Day == DateTime.Now.DayOfWeek).FirstOrDefault();
                    if (today != null && today.DayTimesAvailable != null)
                    {
                        var timeSpan = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, DateTime.Now.Second);

                        foreach (var time in today.DayTimesAvailable)
                        {
                            if (time.StartSecond <= timeSpan.TotalSeconds && time.EndSecond > timeSpan.TotalSeconds)
                            {
                                product.DisallowPurchase = false;
                                product.DisallowPurchaseReason = string.Empty;
                            }
                        }
                    }
                }
            }

            if (product.ProductType == ProductType.ProductTime)
            {
                if (_hostGroupViewState.HostGroupId.HasValue && product.TimeProduct.DisallowedHostGroups.Contains(_hostGroupViewState.HostGroupId.Value))
                {
                    product.DisallowPurchase = true;
                    product.DisallowPurchaseReason = _localizationService.GetString(nameof(Gizmo.Client.UI.Resources.Properties.Resources.GIZ_PRODUCT_TIME_NOT_AVAILABLE_ON_THIS_HOST));
                }

                if (product.TimeProduct.UsageAvailability != null)
                {
                    DateTime? lastTimeRangeEnd = null;

                    if (product.TimeProduct.UsageAvailability.DateRange && product.TimeProduct.UsageAvailability.EndDate.HasValue && product.TimeProduct.UsageAvailability.TimeRange)
                    {
                        int days = 6;
                        if (product.TimeProduct.UsageAvailability.StartDate.HasValue)
                        {
                            days = Math.Min((int)product.TimeProduct.UsageAvailability.EndDate.Value.Subtract(product.TimeProduct.UsageAvailability.StartDate.Value).TotalDays, days); //TODO: AAA REVIEW
                        }
                        for (int i = 0; i < days; i++)
                        {
                            var date = product.TimeProduct.UsageAvailability.EndDate.Value.AddDays(i * -1);
                            var lastEndDate = product.TimeProduct.UsageAvailability.DaysAvailable.Where(a => a.Day == date.DayOfWeek).FirstOrDefault();
                            if (lastEndDate != null && lastEndDate.DayTimesAvailable != null)
                            {
                                var lastEndSecond = lastEndDate.DayTimesAvailable.OrderByDescending(a => a.EndSecond).Select(a => a.EndSecond).FirstOrDefault();
                                TimeSpan endTimeSpan = TimeSpan.FromSeconds(lastEndSecond);
                                lastTimeRangeEnd = new DateTime(date.Year, date.Month, date.Day, endTimeSpan.Hours, endTimeSpan.Minutes, endTimeSpan.Seconds);
                                break;
                            }
                        }
                    }

                    bool expired = (product.TimeProduct.UsageAvailability.EndDate.HasValue && product.TimeProduct.UsageAvailability.EndDate.Value.AddDays(1) < DateTime.Now) || (lastTimeRangeEnd.HasValue && lastTimeRangeEnd.Value < DateTime.Now);

                    if (product.TimeProduct.UsageAvailability.DateRange &&
                        ((product.TimeProduct.UsageAvailability.StartDate.HasValue && product.TimeProduct.UsageAvailability.StartDate.Value > DateTime.Now) ||
                        expired))
                    {
                        if (product.TimeProduct.UsageAvailability.StartDate.HasValue && product.TimeProduct.UsageAvailability.StartDate.Value > DateTime.Now)
                        {
                            product.DisallowUse = true;
                        }
                        else if (expired)
                        {
                            product.DisallowUse = true;
                        }
                    }
                    else if (product.TimeProduct.UsageAvailability.DaysAvailable.Count() > 0)
                    {
                        product.DisallowUse = true;

                        var today = product.TimeProduct.UsageAvailability.DaysAvailable.Where(a => a.Day == DateTime.Now.DayOfWeek).FirstOrDefault();
                        if (today != null && today.DayTimesAvailable != null)
                        {
                            var timeSpan = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, DateTime.Now.Second);

                            foreach (var time in today.DayTimesAvailable)
                            {
                                if (time.StartSecond <= timeSpan.TotalSeconds && time.EndSecond > timeSpan.TotalSeconds)
                                {
                                    product.DisallowUse = false;
                                }
                            }
                        }
                    }
                }
            }
        }

        private UserProductViewState Map(UserProductModel model, UserProductViewState? viewState = null)
        {
            var result = viewState ?? CreateDefaultViewState(model.Id);

            result.Name = model.Name;
            result.ProductGroupId = model.ProductGroupId;
            result.Description = model.Description;
            result.ProductType = model.ProductType;
            result.UnitPrice = model.Price;
            result.UnitPointsPrice = model.PointsPrice;
            result.UnitPointsAward = model.PointsAward;
            result.DefaultImageId = model.DefaultImageId;
            result.PurchaseOptions = model.PurchaseOptions;
            result.OrderOptions = model.OrderOptions;
            result.DisplayOrder = model.DisplayOrder;
            result.CreatedTime = model.CreatedTime;
            result.IsDeleted = model.IsDeleted;
            if (model.PurchaseAvailability != null)
            {
                var hasDateRange = model.PurchaseAvailability.DateRange && (model.PurchaseAvailability.StartDate.HasValue || model.PurchaseAvailability.EndDate.HasValue);
                var hasTimeRange = model.PurchaseAvailability.TimeRange; // && model.PurchaseAvailability.DaysAvailable.Where(a => a.DayTimesAvailable != null && a.DayTimesAvailable.Count() > 0).Count() > 0;

                if (hasDateRange || hasTimeRange)
                {
                    var purchaseAvailability = ServiceProvider.GetRequiredService<ProductAvailabilityViewState>();

                    if (hasDateRange)
                    {
                        purchaseAvailability.DateRange = model.PurchaseAvailability.DateRange;
                        purchaseAvailability.StartDate = model.PurchaseAvailability.StartDate;
                        purchaseAvailability.EndDate = model.PurchaseAvailability.EndDate;
                    }

                    if (hasTimeRange)
                    {
                        purchaseAvailability.TimeRange = model.PurchaseAvailability.TimeRange;

                        var daysAvailable = new List<ProductAvailabilityDayViewState>();

                        if (model.PurchaseAvailability.DaysAvailable != null)
                        {
                            foreach (var day in model.PurchaseAvailability.DaysAvailable)
                            {
                                var dayAvailable = ServiceProvider.GetRequiredService<ProductAvailabilityDayViewState>();

                                dayAvailable.Day = day.Day;

                                if (day.DayTimesAvailable != null)
                                {
                                    var timesAvailable = new List<ProductAvailabilityDayTimeViewState>();

                                    foreach (var time in day.DayTimesAvailable)
                                    {
                                        var timeAvailable = ServiceProvider.GetRequiredService<ProductAvailabilityDayTimeViewState>();

                                        timeAvailable.StartSecond = time.StartSecond;
                                        timeAvailable.EndSecond = time.EndSecond;

                                        timesAvailable.Add(timeAvailable);
                                    }

                                    dayAvailable.DayTimesAvailable = timesAvailable;
                                }

                                daysAvailable.Add(dayAvailable);
                            }
                        }

                        purchaseAvailability.DaysAvailable = daysAvailable;
                    }

                    result.PurchaseAvailability = purchaseAvailability;
                }
            }

            result.IsStockLimited = model.IsStockLimited;
            result.IsRestrictedForGuest = model.IsRestrictedForGuest;
            result.IsRestrictedForUserGroup = model.IsRestrictedForUserGroup;
            result.IsRestrictedForBranch = model.IsRestrictedForBranch;
            result.HiddenHostGroups = model.HiddenHostGroups;

            if (model.ProductType == ProductType.ProductBundle)
            {
                result.BundledProducts = model.Bundle?.BundledProducts.Select(bundle =>
                {
                    var bundledProductResult = ServiceProvider.GetRequiredService<UserProductBundledViewState>();
                    bundledProductResult.Id = bundle.ProductId;
                    bundledProductResult.Quantity = bundle.Quantity;
                    return bundledProductResult;
                }).ToList() ?? Enumerable.Empty<UserProductBundledViewState>();
            }
            else if (model.ProductType == ProductType.ProductTime)
            {
                if (model.TimeProduct != null)
                {
                    var timeProductResult = ServiceProvider.GetRequiredService<UserProductTimeViewState>();

                    timeProductResult.Minutes = model.TimeProduct.Minutes;

                    if (model.TimeProduct.UsageAvailability != null)
                    {
                        var hasDateRange = model.TimeProduct.UsageAvailability.DateRange && (model.TimeProduct.UsageAvailability.StartDate.HasValue || model.TimeProduct.UsageAvailability.EndDate.HasValue);
                        var hasTimeRange = model.TimeProduct.UsageAvailability.TimeRange; // && model.TimeProduct.UsageAvailability.DaysAvailable.Where(a => a.DayTimesAvailable != null && a.DayTimesAvailable.Count() > 0).Count() > 0;

                        if (hasDateRange || hasTimeRange)
                        {
                            var usageAvailability = ServiceProvider.GetRequiredService<ProductAvailabilityViewState>();

                            if (hasDateRange)
                            {
                                usageAvailability.DateRange = model.TimeProduct.UsageAvailability.DateRange;
                                usageAvailability.StartDate = model.TimeProduct.UsageAvailability.StartDate;
                                usageAvailability.EndDate = model.TimeProduct.UsageAvailability.EndDate;
                            }

                            if (hasTimeRange)
                            {
                                usageAvailability.TimeRange = model.TimeProduct.UsageAvailability.TimeRange;

                                var daysAvailable = new List<ProductAvailabilityDayViewState>();

                                if (model.TimeProduct.UsageAvailability.DaysAvailable != null)
                                {
                                    foreach (var day in model.TimeProduct.UsageAvailability.DaysAvailable)
                                    {
                                        var dayAvailable = ServiceProvider.GetRequiredService<ProductAvailabilityDayViewState>();

                                        dayAvailable.Day = day.Day;

                                        if (day.DayTimesAvailable != null)
                                        {
                                            var timesAvailable = new List<ProductAvailabilityDayTimeViewState>();

                                            foreach (var time in day.DayTimesAvailable)
                                            {
                                                var timeAvailable = ServiceProvider.GetRequiredService<ProductAvailabilityDayTimeViewState>();

                                                timeAvailable.StartSecond = time.StartSecond;
                                                timeAvailable.EndSecond = time.EndSecond;

                                                timesAvailable.Add(timeAvailable);
                                            }

                                            dayAvailable.DayTimesAvailable = timesAvailable;
                                        }

                                        daysAvailable.Add(dayAvailable);
                                    }
                                }

                                usageAvailability.DaysAvailable = daysAvailable;
                            }

                            timeProductResult.UsageAvailability = usageAvailability;
                        }
                    }

                    timeProductResult.DisallowedHostGroups = model.TimeProduct.DisallowedHostGroups;
                    timeProductResult.ExpiresAfter = model.TimeProduct.ExpiresAfter;
                    timeProductResult.ExpirationOptions = model.TimeProduct.ExpirationOptions;
                    timeProductResult.ExpireFromOptions = model.TimeProduct.ExpireFromOptions;
                    timeProductResult.ExpireAfterType = model.TimeProduct.ExpireAfterType;
                    timeProductResult.ExpireAtDayTimeMinute = model.TimeProduct.ExpireAtDayTimeMinute;
                    timeProductResult.IsRestrictedForHostGroup = model.TimeProduct.IsRestrictedForHostGroup;

                    result.TimeProduct = timeProductResult;
                }
            }

            RefreshProductAvailability(result);

            return result;
        }
        #endregion

        /// <summary>
        /// Gets filtered user product states.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>User product states.</returns>
        /// <remarks>
        /// Only user product states that pass the filters will be returned.
        /// </remarks>
        public async Task<IEnumerable<UserProductViewState>> GetFilteredStatesAsync(string? searchPattern, CancellationToken cancellationToken = default)
        {
            var states = await GetStatesAsync(cancellationToken);

            //only non deleted products
            states = states.Where(product => !product.IsDeleted);

            //only include products allowing client order
            states = states.Where(product => !product.OrderOptions.HasFlag(OrderOptionType.DisallowAllowOrder));

            //only include non marked products, they can only be purchased directly at counter
            states = states.Where(product => !product.OrderOptions.HasFlag(OrderOptionType.IsMarkedProduct));

            //Only include products that is allowed for guests.
            states = states.Where(a => !a.IsRestrictedForGuest);

            //only include products that is allowing sale
            states = states.Where(a => !a.OrderOptions.HasFlag(OrderOptionType.RestrictSale));

            //only include products that is allowed for specified user group
            states = states.Where(a => !a.IsRestrictedForUserGroup);

            //only include products that is enabled for the branch of the current session
            states = states.Where(a => !a.IsRestrictedForBranch);

            if (_hostGroupViewState.HostGroupId.HasValue)
            {
                //only include products that is visible for specified host group
                states = states.Where(a => !a.HiddenHostGroups.Contains(_hostGroupViewState.HostGroupId.Value));

                ////Only include time products that are allowed for specified host group.
                //states = states.Where(a => a.ProductType != ProductType.ProductTime || (a.ProductType == ProductType.ProductTime && !a.TimeProduct.DisallowedHostGroups.Contains(_hostGroupViewState.HostGroupId.Value)));
            }

            if (!string.IsNullOrEmpty(searchPattern))
            {
                states = states.Where(a => a.Name.Contains(searchPattern, StringComparison.InvariantCultureIgnoreCase));
            }

            return states.ToList();
        }

        private async void ProductDisallowedRefreshCallback(object? state)
        {
            if (await _disallowedRefreshLock.WaitAsync(TimeSpan.Zero))
            {
                try
                {
                    var minute = DateTime.Now.Minute;
                    if (minute != _catalogSyncMinute)
                    {
                        _catalogSyncMinute = minute;
                        await ReloadCatalogAsync();
                    }

                    var products = await GetFilteredStatesAsync(null, default);
                    foreach (var product in products)
                    {
                        var wasDissallowed = product.DisallowPurchase;
                        var wasDisallowUse = product.DisallowUse;
                        RefreshProductAvailability(product);
                        if (wasDissallowed != product.DisallowPurchase || wasDisallowUse != product.DisallowUse)
                            DebounceViewStateChange(product);
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex, "Failed to refresh dissalowed purchase.");
                }
                finally
                {
                    _disallowedRefreshLock.Release();
                }
            }
        }
    }
}
