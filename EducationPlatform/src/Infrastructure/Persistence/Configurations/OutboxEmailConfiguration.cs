using Infrastructure.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
    {
        public void Configure(EntityTypeBuilder<OutboxEmail> entity)
        {
            entity.ToTable("OutboxEmails");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.ToAddress).IsRequired().HasMaxLength(320);
            entity.Property(e => e.Subject).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Body).IsRequired();
            entity.Property(e => e.LastError).HasMaxLength(1000);

            // The sender only ever looks for what is still to be sent, so index just those rows
            entity.HasIndex(e => e.NextAttemptAt)
                  .HasFilter("\"SentAt\" IS NULL AND \"FailedAt\" IS NULL");
        }
    }
}
