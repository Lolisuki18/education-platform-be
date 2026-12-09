using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services
{
    /// <summary>
    /// Lets a background job run on one instance at a time when the API is deployed on several. It uses a PostgreSQL advisory
    /// lock, which belongs to the database connection: it is released when the job ends, and also when the instance dies.
    /// </summary>
    public static class JobLock
    {
        /// <summary>Runs <paramref name="job"/> if no other instance holds the lock <paramref name="key"/>; returns whether it ran.</summary>
        public static async Task<bool> RunExclusivelyAsync(EducationPlatformDBContext db, long key, Func<Task> job, CancellationToken ct)
        {
            // The lock lives on one connection: keep it open for the whole job
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                var acquired = await db.Database
                    .SqlQuery<bool>($"SELECT pg_try_advisory_lock({key}) AS \"Value\"")
                    .SingleAsync(ct);
                if (!acquired)
                    return false;

                try
                {
                    await job();
                    return true;
                }
                finally
                {
                    await db.Database.SqlQuery<bool>($"SELECT pg_advisory_unlock({key}) AS \"Value\"").SingleAsync(CancellationToken.None);
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
