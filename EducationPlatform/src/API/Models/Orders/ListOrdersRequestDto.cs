namespace API.Models.Orders
{
    public class ListOrdersRequestDto
    {
        /// <summary>Created | Pending (paid) | Cancelled. Anything else means every status.</summary>
        public string? Status { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
