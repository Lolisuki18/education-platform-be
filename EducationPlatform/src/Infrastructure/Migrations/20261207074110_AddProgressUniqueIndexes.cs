using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProgressUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Two requests that raced used to create the same progress row twice. A unique index cannot be built over
            // duplicates, so keep the most advanced row of each group (completed first, then the most attempts) and drop the rest.
            // Rows are removed from the bottom up; the foreign keys cascade, so what hangs off a dropped row goes with it.
            migrationBuilder.Sql(@"
                DELETE FROM ""QuizProgresses"" q USING (
                    SELECT ""QuizProgressID"", ROW_NUMBER() OVER (
                        PARTITION BY ""LessonProgressID"", ""QuizID""
                        ORDER BY ""IsCorrect"" DESC, ""AttemptCount"" DESC, ""QuizProgressID"") AS rn
                    FROM ""QuizProgresses"") d
                WHERE q.""QuizProgressID"" = d.""QuizProgressID"" AND d.rn > 1;");

            migrationBuilder.Sql(@"
                DELETE FROM ""LessonProgresses"" l USING (
                    SELECT ""LessonProgressID"", ROW_NUMBER() OVER (
                        PARTITION BY ""ChapterProgressID"", ""LessonID""
                        ORDER BY ""IsCompleted"" DESC, ""LessonProgressID"") AS rn
                    FROM ""LessonProgresses"") d
                WHERE l.""LessonProgressID"" = d.""LessonProgressID"" AND d.rn > 1;");

            migrationBuilder.Sql(@"
                DELETE FROM ""ChapterProgresses"" c USING (
                    SELECT ""ChapterProgressID"", ROW_NUMBER() OVER (
                        PARTITION BY ""CourseProgressID"", ""ChapterID""
                        ORDER BY ""IsCompleted"" DESC, ""ChapterProgressID"") AS rn
                    FROM ""ChapterProgresses"") d
                WHERE c.""ChapterProgressID"" = d.""ChapterProgressID"" AND d.rn > 1;");

            migrationBuilder.DropIndex(
                name: "IX_QuizProgresses_LessonProgressID",
                table: "QuizProgresses");

            migrationBuilder.DropIndex(
                name: "IX_LessonProgresses_ChapterProgressID",
                table: "LessonProgresses");

            migrationBuilder.DropIndex(
                name: "IX_ChapterProgresses_CourseProgressID",
                table: "ChapterProgresses");

            migrationBuilder.CreateIndex(
                name: "IX_QuizProgresses_LessonProgressID_QuizID",
                table: "QuizProgresses",
                columns: new[] { "LessonProgressID", "QuizID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LessonProgresses_ChapterProgressID_LessonID",
                table: "LessonProgresses",
                columns: new[] { "ChapterProgressID", "LessonID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChapterProgresses_CourseProgressID_ChapterID",
                table: "ChapterProgresses",
                columns: new[] { "CourseProgressID", "ChapterID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QuizProgresses_LessonProgressID_QuizID",
                table: "QuizProgresses");

            migrationBuilder.DropIndex(
                name: "IX_LessonProgresses_ChapterProgressID_LessonID",
                table: "LessonProgresses");

            migrationBuilder.DropIndex(
                name: "IX_ChapterProgresses_CourseProgressID_ChapterID",
                table: "ChapterProgresses");

            migrationBuilder.CreateIndex(
                name: "IX_QuizProgresses_LessonProgressID",
                table: "QuizProgresses",
                column: "LessonProgressID");

            migrationBuilder.CreateIndex(
                name: "IX_LessonProgresses_ChapterProgressID",
                table: "LessonProgresses",
                column: "ChapterProgressID");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterProgresses_CourseProgressID",
                table: "ChapterProgresses",
                column: "CourseProgressID");
        }
    }
}
