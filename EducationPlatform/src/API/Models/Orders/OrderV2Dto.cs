using System.Text.Json.Serialization;
using Application.Results;
using Domain.OrderManagement.Enum;

namespace API.Models.Orders
{
    /// <summary>The states of an order as API v2 names them.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum OrderStatusV2
    {
        /// <summary>Awaiting payment.</summary>
        Created = 1,

        /// <summary>Paid (v1 called this state "Pending").</summary>
        Paid = 2,

        /// <summary>Not paid in time, or abandoned.</summary>
        Cancelled = 3,

        /// <summary>The money was returned to the student.</summary>
        Refunded = 4,
    }

    /// <summary>An order as API v2 returns it. Same fields as v1; only the name of the paid state differs.</summary>
    public class OrderV2Dto
    {
        public Guid OrderID { get; set; }
        public long OrderCode { get; set; }
        public decimal PlatformAmount { get; set; }
        public decimal TeacherAmount { get; set; }
        public OrderMethod Method { get; set; }
        public OrderStatusV2 Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? PaidAt { get; set; }
        public Guid StudentID { get; set; }
        public Guid CourseID { get; set; }
        public string? CheckoutUrl { get; set; }
        public Guid? BundleID { get; set; }

        public static OrderV2Dto From(OrderDTO order) => new()
        {
            OrderID = order.OrderID,
            OrderCode = order.OrderCode,
            PlatformAmount = order.PlatformAmount,
            TeacherAmount = order.TeacherAmount,
            Method = order.Method,
            Status = order.Status switch
            {
                OrderStatus.Created => OrderStatusV2.Created,
                OrderStatus.Paid => OrderStatusV2.Paid,
                OrderStatus.Cancelled => OrderStatusV2.Cancelled,
                OrderStatus.Refunded => OrderStatusV2.Refunded,
                _ => throw new InvalidOperationException($"Unknown order status {order.Status}.")
            },
            CreatedAt = order.CreatedAt,
            PaidAt = order.PaidAt,
            StudentID = order.StudentID,
            CourseID = order.CourseID,
            CheckoutUrl = order.CheckoutUrl,
            BundleID = order.BundleID
        };
    }
}
