using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCouponScopeAndQuestionModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BestAnswerID",
                table: "LessonQuestions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HiddenAt",
                table: "LessonQuestions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPrivate",
                table: "LessonQuestions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "CourseID",
                table: "Coupons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DiscountPercent",
                table: "Coupons",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Coupons_CourseID",
                table: "Coupons",
                column: "CourseID");

            migrationBuilder.AddForeignKey(
                name: "FK_Coupons_Courses_CourseID",
                table: "Coupons",
                column: "CourseID",
                principalTable: "Courses",
                principalColumn: "CourseID",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Coupons_Courses_CourseID",
                table: "Coupons");

            migrationBuilder.DropIndex(
                name: "IX_Coupons_CourseID",
                table: "Coupons");

            migrationBuilder.DropColumn(
                name: "BestAnswerID",
                table: "LessonQuestions");

            migrationBuilder.DropColumn(
                name: "HiddenAt",
                table: "LessonQuestions");

            migrationBuilder.DropColumn(
                name: "IsPrivate",
                table: "LessonQuestions");

            migrationBuilder.DropColumn(
                name: "CourseID",
                table: "Coupons");

            migrationBuilder.DropColumn(
                name: "DiscountPercent",
                table: "Coupons");
        }
    }
}
