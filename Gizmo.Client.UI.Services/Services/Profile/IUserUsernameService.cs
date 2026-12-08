namespace Gizmo.Client.UI.Services
{
    /// <summary>
    /// Username of the signed-in user (api/user/v3/profile/username).
    /// </summary>
    public interface IUserUsernameService
    {
        /// <summary>
        /// Changes the username of the signed-in user.
        /// API failures other than a used username are propagated to the caller.
        /// </summary>
        Task<UserUsernameChangeResult> ChangeAsync(string newUsername, CancellationToken cancellationToken = default);
    }
}
