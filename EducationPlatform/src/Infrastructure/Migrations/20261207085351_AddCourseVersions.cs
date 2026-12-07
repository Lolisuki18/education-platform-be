using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCourseVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceQuizID",
                table: "Quizzes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceLessonID",
                table: "Lessons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CourseVersionID",
                table: "Enrollments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CourseVersionID",
                table: "Chapters",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceChapterID",
                table: "Chapters",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CourseVersions",
                columns: table => new
                {
                    CourseVersionID = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseID = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AdminNote = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RejectedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseVersions", x => x.CourseVersionID);
                    table.ForeignKey(
                        name: "FK_CourseVersions_Courses_CourseID",
                        column: x => x.CourseID,
                        principalTable: "Courses",
                        principalColumn: "CourseID",
                        onDelete: ReferentialAction.Cascade);
                });

            // Every existing course becomes its own first version, standing where the course stood: a published course
            // gets a published version, a rejected one a rejected version, and so on.
            migrationBuilder.Sql(@"
                INSERT INTO ""CourseVersions"" (""CourseVersionID"", ""CourseID"", ""Number"", ""Status"", ""AdminNote"", ""CreatedAt"", ""SubmittedAt"", ""RejectedAt"", ""PublishedAt"")
                SELECT gen_random_uuid(), c.""CourseID"", 1, c.""Status"", c.""AdminNote"", c.""CreatedAt"", c.""CreatedAt"", c.""RejectedAt"", c.""PublishedAt""
                FROM ""Courses"" c;
            ");

            // Everything that exists belongs to that first version, and every student is pinned to it
            migrationBuilder.Sql(@"
                UPDATE ""Chapters"" ch SET ""CourseVersionID"" = v.""CourseVersionID""
                FROM ""CourseVersions"" v WHERE v.""CourseID"" = ch.""CourseID"" AND v.""Number"" = 1;
            ");
            migrationBuilder.Sql(@"
                UPDATE ""Enrollments"" e SET ""CourseVersionID"" = v.""CourseVersionID""
                FROM ""CourseVersions"" v WHERE v.""CourseID"" = e.""CourseID"" AND v.""Number"" = 1;
            ");

            migrationBuilder.AlterColumn<Guid>(
                name: "CourseVersionID",
                table: "Chapters",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CourseVersionID",
                table: "Enrollments",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_CourseVersionID",
                table: "Enrollments",
                column: "CourseVersionID");

            migrationBuilder.CreateIndex(
                name: "IX_Chapters_CourseVersionID",
                table: "Chapters",
                column: "CourseVersionID");

            migrationBuilder.CreateIndex(
                name: "IX_CourseVersions_CourseID_Number",
                table: "CourseVersions",
                columns: new[] { "CourseID", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourseVersions_CourseID_Open",
                table: "CourseVersions",
                column: "CourseID",
                unique: true,
                filter: "\"Status\" IN (1, 4) OR (\"Status\" = 2 AND \"PublishedAt\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_CourseVersions_CourseID_Published",
                table: "CourseVersions",
                columns: new[] { "CourseID", "Status" },
                unique: true,
                filter: "\"Status\" = 3");

            migrationBuilder.AddForeignKey(
                name: "FK_Chapters_CourseVersions_CourseVersionID",
                table: "Chapters",
                column: "CourseVersionID",
                principalTable: "CourseVersions",
                principalColumn: "CourseVersionID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Enrollments_CourseVersions_CourseVersionID",
                table: "Enrollments",
                column: "CourseVersionID",
                principalTable: "CourseVersions",
                principalColumn: "CourseVersionID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Chapters_CourseVersions_CourseVersionID",
                table: "Chapters");

            migrationBuilder.DropForeignKey(
                name: "FK_Enrollments_CourseVersions_CourseVersionID",
                table: "Enrollments");

            migrationBuilder.DropTable(
                name: "CourseVersions");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_CourseVersionID",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_Chapters_CourseVersionID",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "SourceQuizID",
                table: "Quizzes");

            migrationBuilder.DropColumn(
                name: "SourceLessonID",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "CourseVersionID",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "CourseVersionID",
                table: "Chapters");

            migrationBuilder.DropColumn(
                name: "SourceChapterID",
                table: "Chapters");
        }
    }
}
