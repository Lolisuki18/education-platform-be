using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAssignmentLineage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceAssignmentID",
                table: "Assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_SourceAssignmentID",
                table: "Assignments",
                column: "SourceAssignmentID");

            // Copies made before this column existed: the original is the assignment of the same title in the lesson the copy's
            // lesson was copied from. Best effort; an assignment renamed in between simply stays without a lineage.
            migrationBuilder.Sql(@"
                UPDATE ""Assignments"" a
                SET ""SourceAssignmentID"" = (
                    SELECT o.""AssignmentID""
                    FROM ""Assignments"" o
                    WHERE o.""LessonID"" = l.""SourceLessonID"" AND o.""Title"" = a.""Title""
                    LIMIT 1)
                FROM ""Lessons"" l
                WHERE l.""LessonID"" = a.""LessonID"" AND l.""SourceLessonID"" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Assignments_SourceAssignmentID",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentID",
                table: "Assignments");
        }
    }
}
