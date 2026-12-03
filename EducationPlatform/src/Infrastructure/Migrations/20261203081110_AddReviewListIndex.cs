using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewListIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CourseReviews_CourseID",
                table: "CourseReviews");

            migrationBuilder.CreateIndex(
                name: "IX_CourseReviews_CourseID_CreatedAt_Id",
                table: "CourseReviews",
                columns: new[] { "CourseID", "CreatedAt", "Id" },
                descending: new[] { false, true, true },
                filter: "\"DeleteAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CourseReviews_CourseID_CreatedAt_Id",
                table: "CourseReviews");

            migrationBuilder.CreateIndex(
                name: "IX_CourseReviews_CourseID",
                table: "CourseReviews",
                column: "CourseID");
        }
    }
}
