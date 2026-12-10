using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MAJ_DB.Migrations
{
    /// <inheritdoc />
    public partial class AgregarHistorialMonitoreo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HistorialMonitoreo",
                columns: table => new
                {
                    IdHistorial = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IdInstancia = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FechaChequeo = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HealthScore = table.Column<decimal>(type: "decimal(5,2)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistorialMonitoreo", x => x.IdHistorial);
                    table.ForeignKey(
                        name: "FK_HistorialMonitoreo_InstanciasServidor_IdInstancia",
                        column: x => x.IdInstancia,
                        principalTable: "InstanciasServidor",
                        principalColumn: "IdInstancia",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HistorialMonitoreo_IdInstancia",
                table: "HistorialMonitoreo",
                column: "IdInstancia");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HistorialMonitoreo");
        }
    }
}
