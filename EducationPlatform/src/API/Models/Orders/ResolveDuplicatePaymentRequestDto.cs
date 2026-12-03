using System.ComponentModel.DataAnnotations;

namespace API.Models.Orders
{
    public class ResolveDuplicatePaymentRequestDto
    {
        /// <summary>The refund reference (bank transfer or PayOS refund id), or the reason for dismissing. Required.</summary>
        [Required]
        [MaxLength(500)]
        public string Note { get; set; } = string.Empty;
    }
}
