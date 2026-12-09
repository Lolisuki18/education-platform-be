using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionReviewAndPendingDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PendingDescription",
                table: "CourseVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PendingGradeID",
                table: "CourseVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingLearningOutcomes",
                table: "CourseVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingPrerequisites",
                table: "CourseVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PendingSubjectID",
                table: "CourseVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingThumbnailName",
                table: "CourseVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingTitle",
                table: "CourseVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReviewApproved",
                table: "CourseVersions",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "CourseVersions",
                type: "timestamp with time zone",
                nullable: true);

            // Decisions made before this column existed: a version that went live was approved when it was published, one that was
            // sent back and never went live was rejected. (A course published without a review cannot be told apart in old data.)
            migrationBuilder.Sql("""
                UPDATE "CourseVersions"
                SET "ReviewedAt" = "PublishedAt", "ReviewApproved" = TRUE
                WHERE "PublishedAt" IS NOT NULL AND "SubmittedAt" IS NOT NULL;

                UPDATE "CourseVersions"
                SET "ReviewedAt" = "RejectedAt", "ReviewApproved" = FALSE
                WHERE "PublishedAt" IS NULL AND "RejectedAt" IS NOT NULL AND "SubmittedAt" IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_CourseVersions_PendingGradeID",
                table: "CourseVersions",
                column: "PendingGradeID");

            migrationBuilder.CreateIndex(
                name: "IX_CourseVersions_PendingSubjectID",
                table: "CourseVersions",
                column: "PendingSubjectID");

            migrationBuilder.AddForeignKey(
                name: "FK_CourseVersions_Grades_PendingGradeID",
                table: "CourseVersions",
                column: "PendingGradeID",
                principalTable: "Grades",
                principalColumn: "GradeID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CourseVersions_Subjects_PendingSubjectID",
                table: "CourseVersions",
                column: "PendingSubjectID",
                principalTable: "Subjects",
                principalColumn: "SubjectID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CourseVersions_Grades_PendingGradeID",
                table: "CourseVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_CourseVersions_Subjects_PendingSubjectID",
                table: "CourseVersions");

            migrationBuilder.DropIndex(
                name: "IX_CourseVersions_PendingGradeID",
                table: "CourseVersions");

            migrationBuilder.DropIndex(
                name: "IX_CourseVersions_PendingSubjectID",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingDescription",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingGradeID",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingLearningOutcomes",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingPrerequisites",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingSubjectID",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingThumbnailName",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "PendingTitle",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "ReviewApproved",
                table: "CourseVersions");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "CourseVersions");
        }
    }
}
