namespace Gizmo.Client.UI.Services
{
    /// <summary>
    /// An agreement to display after sign-in.
    /// </summary>
    public sealed class PendingAgreement
    {
        /// <summary>
        /// The agreement identifier used when saving acceptance.
        /// </summary>
        public int Id { get; init; }

        /// <summary>
        /// The dialog title, or null if no title was supplied.
        /// </summary>
        public string? Name { get; init; }

        /// <summary>
        /// The agreement text, or null if no text was supplied.
        /// </summary>
        public string? Agreement { get; init; }

        /// <summary>
        /// Whether the user can decline and remain signed in.
        /// </summary>
        public bool IsRejectable { get; init; }

        /// <summary>
        /// Whether the agreement is always shown and acceptance is skipped.
        /// </summary>
        public bool IgnoreState { get; init; }
    }
}
