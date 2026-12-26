using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalTradingJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPeriodGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PeriodGoals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    AccountId = table.Column<Guid>(type: "TEXT", nullable: true),
                    AccountDisplayName = table.Column<string>(type: "TEXT", nullable: true),
                    Text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PeriodGoals", x => x.Id);
                    table.CheckConstraint("CK_PeriodGoals_Kind", "Kind IN (0,1)");
                    table.CheckConstraint("CK_PeriodGoals_Revision", "Revision >= 1");
                    table.CheckConstraint("CK_PeriodGoals_Text", "length(Text) <= 500");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PeriodGoals_Kind_FirstDate",
                table: "PeriodGoals",
                columns: new[] { "Kind", "FirstDate" },
                unique: true,
                filter: "\"AccountId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PeriodGoals_Kind_FirstDate_AccountId",
                table: "PeriodGoals",
                columns: new[] { "Kind", "FirstDate", "AccountId" },
                unique: true,
                filter: "\"AccountId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PeriodGoals");
        }
    }
}
