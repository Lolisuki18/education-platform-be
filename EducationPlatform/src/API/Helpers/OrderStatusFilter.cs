using Domain.OrderManagement.Enum;

namespace API.Helpers
{
    /// <summary>Reads the <c>status</c> filter of the order list. "Pending" is the v1 name of <see cref="OrderStatus.Paid"/>; both work on both versions.</summary>
    public static class OrderStatusFilter
    {
        public static OrderStatus? Parse(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (string.Equals(value.Trim(), "Pending", StringComparison.OrdinalIgnoreCase))
                return OrderStatus.Paid;

            return Enum.TryParse<OrderStatus>(value, true, out var status) && Enum.IsDefined(status) ? status : null;
        }
    }
}
