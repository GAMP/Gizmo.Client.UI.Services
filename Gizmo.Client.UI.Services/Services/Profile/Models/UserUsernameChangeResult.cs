namespace Gizmo.Client.UI.Services
{
    /// <summary>
    /// Result of the username change of the current user.
    /// </summary>
    public enum UserUsernameChangeResult
    {
        Success,

        /// <summary>
        /// The username is used by another user.
        /// </summary>
        UsernameInUse
    }
}
