using Gizmo.Web.Api.Models;
using Gizmo.Web.Api.User.Clients;

namespace Gizmo.Client.UI.Services
{
    internal sealed class UserPendingAgreementsService : IUserPendingAgreementsService
    {
        private readonly PendingUserAgreementsWebApiClient _client;

        public UserPendingAgreementsService(PendingUserAgreementsWebApiClient client)
        {
            _client = client;
        }

        public async Task<IReadOnlyList<PendingAgreement>> GetPendingAsync(CancellationToken cancellationToken = default)
        {
            var filter = new UserAgreementsFilter();
            var agreements = new List<PendingAgreement>();

            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await _client.GetPendingAsync(filter, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                agreements.AddRange(result.Data.Select(agreement => new PendingAgreement
                {
                    Id = agreement.Id,
                    Name = agreement.Name,
                    Agreement = agreement.Agreement,
                    IsRejectable = agreement.IsRejectable,
                    IgnoreState = agreement.IgnoreState
                }));
                filter.Pagination.Cursor = result.NextCursor;
            }
            while (filter.Pagination.Cursor is not null);

            return agreements;
        }

        public async Task AcceptAsync(int agreementId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _client.AcceptAsync(agreementId, cancellationToken);
        }
    }
}
