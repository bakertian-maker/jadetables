using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GameWeb.Data.Migrations
{
    /// <inheritdoc />
    public partial class GameHealth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GameFaults",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    At = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    Game = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    RoomCode = table.Column<string>(type: "char(5)", nullable: true),
                    Message = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameFaults", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlayedGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Game = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    RoomCode = table.Column<string>(type: "char(5)", nullable: false),
                    Mode = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    Level = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    People = table.Column<byte>(type: "tinyint", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    Ending = table.Column<byte>(type: "tinyint", nullable: false),
                    Faults = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayedGames", x => x.Id)
                        .Annotation("SqlServer:Clustered", false);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GameFaults_At",
                table: "GameFaults",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_PlayedGames_StartedAt",
                table: "PlayedGames",
                column: "StartedAt")
                .Annotation("SqlServer:Clustered", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GameFaults");

            migrationBuilder.DropTable(
                name: "PlayedGames");
        }
    }
}
