using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalTradingJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveJournalRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailyJournalRevisions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DailyJournalRevisions",
                columns: table => new
                {
                    JournalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    IsDraft = table.Column<bool>(type: "INTEGER", nullable: false),
                    NeedsImprovement = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: false, defaultValue: ""),
                    NextTradingDay = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: false, defaultValue: ""),
                    SavedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: false),
                    WentWell = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: false, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyJournalRevisions", x => new { x.JournalId, x.Revision });
                    table.CheckConstraint("CK_DailyJournalRevisions_Revision", "\"Revision\" >= 1");
                    table.ForeignKey(
                        name: "FK_DailyJournalRevisions_DailyJournals_JournalId",
                        column: x => x.JournalId,
                        principalTable: "DailyJournals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }
    }
}
