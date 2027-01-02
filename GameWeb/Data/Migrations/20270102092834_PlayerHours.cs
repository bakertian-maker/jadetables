using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameWeb.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlayerHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerHours",
                columns: table => new
                {
                    Hour = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    PlayerKey = table.Column<byte[]>(type: "binary(16)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerHours", x => new { x.Hour, x.PlayerKey });
                });

            // From before this was counted, only the finished games are known.
            migrationBuilder.Sql("""
                INSERT INTO [PlayerHours] ([Hour], [PlayerKey])
                SELECT DISTINCT DATEADD(hour, DATEDIFF(hour, '20200101', g.[StartedAt]), CAST('20200101' AS datetime2(0))), p.[PlayerKey]
                FROM [Games] g JOIN [GamePlayers] p ON p.[GameId] = g.[Id]
                WHERE p.[PlayerKey] IS NOT NULL AND g.[StartedAt] >= DATEADD(day, -90, SYSUTCDATETIME());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlayerHours");
        }
    }
}
