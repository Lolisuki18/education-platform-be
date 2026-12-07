using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeUserEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Addresses are stored in lower case from now on. Rows whose lower-case form is taken by another row are left
            // alone: two accounts cannot be merged automatically, somebody has to decide which one is the real one.
            migrationBuilder.Sql(@"
                UPDATE ""Users"" u
                SET ""Email"" = LOWER(TRIM(u.""Email""))
                WHERE u.""Email"" <> LOWER(TRIM(u.""Email""))
                  AND NOT EXISTS (
                      SELECT 1 FROM ""Users"" o
                      WHERE o.""UserID"" <> u.""UserID"" AND LOWER(TRIM(o.""Email"")) = LOWER(TRIM(u.""Email"")));
            ");

            // Lookups compare LOWER(""Email""), so they need an index on that expression. It is unique (the same mailbox
            // cannot own two accounts) unless old data already holds such a pair: then it is only an index, and the
            // pairs are listed in the warning so they can be resolved by hand.
            migrationBuilder.Sql(@"
                DO $$
                DECLARE duplicates text;
                BEGIN
                    SELECT string_agg(e, ', ') INTO duplicates FROM (
                        SELECT LOWER(TRIM(""Email"")) AS e FROM ""Users""
                        GROUP BY LOWER(TRIM(""Email"")) HAVING COUNT(*) > 1) d;

                    IF duplicates IS NULL THEN
                        CREATE UNIQUE INDEX ""IX_Users_Email_Lower"" ON ""Users"" (LOWER(""Email""));
                    ELSE
                        RAISE WARNING 'Accounts sharing one mailbox, resolve them and make IX_Users_Email_Lower unique: %', duplicates;
                        CREATE INDEX ""IX_Users_Email_Lower"" ON ""Users"" (LOWER(""Email""));
                    END IF;
                END $$;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_Users_Email_Lower"";");
        }
    }
}
