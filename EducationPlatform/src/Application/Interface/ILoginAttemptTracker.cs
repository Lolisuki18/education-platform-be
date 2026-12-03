namespace Application.Interface
{
    /// <summary>
    /// Tracks failed logins per account so a single account cannot be brute-forced from many IP addresses.
    /// </summary>
    public interface ILoginAttemptTracker
    {
        bool IsLockedOut(string key);

        /// <summary>Same as <see cref="IsLockedOut(string)"/> with a custom number of failures that triggers the lock.</summary>
        bool IsLockedOut(string key, int maxFailures);

        void RegisterFailure(string key);

        void Reset(string key);
    }
}
