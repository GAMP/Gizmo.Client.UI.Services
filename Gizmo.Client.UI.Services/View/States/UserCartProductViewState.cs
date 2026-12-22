using Gizmo.UI.View.States;
using Gizmo.Web.Api.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Gizmo.Client.UI.View.States
{
    [Register(Scope = RegisterScope.Transient)]
    public sealed class UserCartProductViewState : ViewStateBase
    {
        /// <summary>
        /// Unique entry id.
        /// </summary>
        public required Guid Guid { get; init; }

        public int? ProductId { get; init; }

        public ProductType ProductEntityType { get; init; }

        public string ProductName { get; init; } = string.Empty;

        public PurchaseOptionType PurchaseOptions { get; init; }

        public int Quantity { get; internal set; }

        public OrderLinePayType PayType { get; internal set; }

        public decimal OriginalUnitPrice { get; internal set; }

        public decimal UnitPrice { get; internal set; }

        public bool IsCustomPrice { get; internal set; }

        public int? UnitPointsPrice { get; internal set; }

        public decimal TotalPrice { get; internal set; }

        public int? TotalPointsPrice { get; internal set; }

        public int? TotalPointsAward { get; internal set; }

        public bool HasError { get; internal set; }

        public string ErrorMessage { get; internal set; } = string.Empty;

        public long Number { get; internal set; }

        public string? Mark { get; internal set; }

        /// <summary>
        /// Server cart entries of a marked product line.
        /// </summary>
        /// <remarks>
        /// The server holds a marked product as one entry per unit, the line shows them as a single line with the quantity equal to the entry count.<br></br>
        /// Empty for any other product line.
        /// </remarks>
        private readonly List<Guid> _markedEntries = [];

        /// <summary>
        /// Gets if the line holds a marked product.
        /// </summary>
        internal bool IsMarked
        {
            get
            {
                lock (_markedEntries)
                    return _markedEntries.Count > 0;
            }
        }

        /// <summary>
        /// Checks if the line owns the specified server entry.
        /// </summary>
        internal bool OwnsEntry(Guid entryId)
        {
            if (Guid == entryId)
                return true;

            lock (_markedEntries)
                return _markedEntries.Contains(entryId);
        }

        /// <summary>
        /// Gets the server entries of a marked product line.
        /// </summary>
        internal Guid[] GetMarkedEntries()
        {
            lock (_markedEntries)
                return [.. _markedEntries];
        }

        internal void AddMarkedEntry(Guid entryId)
        {
            lock (_markedEntries)
            {
                if (!_markedEntries.Contains(entryId))
                    _markedEntries.Add(entryId);
            }
        }

        internal void RemoveMarkedEntry(Guid entryId)
        {
            lock (_markedEntries)
                _markedEntries.Remove(entryId);
        }
    }
}
