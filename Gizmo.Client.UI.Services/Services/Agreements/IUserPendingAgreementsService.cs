namespace Gizmo.Client.UI.Services
{
    public interface IUserPendingAgreementsService
    {
        /// <summary>
        /// Returns agreements to show to the signed-in user in server order.
        /// API failures are propagated to the caller.
        /// </summary>
        Task<IReadOnlyList<PendingAgreement>> GetPendingAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Saves the signed-in user's acceptance of the specified agreement.
        /// API failures are propagated to the caller.
        /// </summary>
        Task AcceptAsync(int agreementId, CancellationToken cancellationToken = default);
    }
}
