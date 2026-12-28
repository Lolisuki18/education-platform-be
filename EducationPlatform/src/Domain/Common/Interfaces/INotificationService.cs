namespace Domain.Common.Interfaces
{
    public interface INotificationService
    {
        Task SendAsync(
            string userId,
            string title,
            string message,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// The same message to many people at once. Implementations should store and deliver them in batches (an
        /// announcement to a big course must not cost one database round trip per student); this default just loops.
        /// </summary>
        async Task SendManyAsync(
            IReadOnlyCollection<string> userIds,
            string title,
            string message,
            CancellationToken cancellationToken = default)
        {
            foreach (var userId in userIds)
                await SendAsync(userId, title, message, cancellationToken);
        }
    }
}
