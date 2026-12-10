namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum RefundStatus
    {
        /// <summary>The student asked for their money back and an administrator has not decided yet.</summary>
        Pending = 1,

        /// <summary>The administrator returned the money (outside the system) and the student lost access to the course.</summary>
        Approved = 2,

        /// <summary>The administrator refused; the student keeps the course.</summary>
        Rejected = 3,
    }
}
