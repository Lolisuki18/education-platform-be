namespace Application.Interface
{
    public interface IVirusScanner
    {
        /// <summary>False when malware was found. True when clean, or when no scanner is configured. Throws when the scan fails.</summary>
        Task<bool> IsCleanAsync(byte[] data, CancellationToken cancellationToken);
    }
}
