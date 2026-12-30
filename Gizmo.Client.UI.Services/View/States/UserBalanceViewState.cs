using Gizmo.UI.View.States;
using Microsoft.Extensions.DependencyInjection;
using System.ComponentModel;

namespace Gizmo.Client.UI.View.States
{
    [Register()]
    public sealed class UserBalanceViewState : ViewStateBase
    {
        #region PROPERTIES

        [DefaultValue(0)]
        public decimal Balance { get; internal set; }

        [DefaultValue(0)]
        public int PointsBalance { get; internal set; }

        [DefaultValue(0)]
        public decimal Outstanding { get; internal set; }

        public TimeSpan? Time { get; internal set; }

        /// <summary>
        /// Gets the moment, in UTC, at which the running session will be ended for a reservation on this host;
        /// null when no reservation limits <see cref="Time"/>.
        /// </summary>
        /// <remarks>
        /// <see cref="Time"/> already stops at this moment. It is here so that a time shorter than the balance
        /// allows can be explained to the user.
        /// </remarks>
        public DateTime? ReservationCutoffTime { get; internal set; }

        /// <summary>
        /// Gets the time <see cref="Time"/> would be without the reservation.
        /// Meaningful only together with <see cref="ReservationCutoffTime"/>; null then means unlimited time.
        /// </summary>
        public TimeSpan? TimeWithoutReservation { get; internal set; }

        #endregion
    }
}
