
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MAJ_DB.Migrations
{
    public partial class AgregarMetricasRendimientoHistorial : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "LatenciaEscrituraMs",
                table: "HistorialMonitoreo",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LatenciaLecturaMs",
                table: "HistorialMonitoreo",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MemoriaSqlMB",
                table: "HistorialMonitoreo",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UsoCpuPorcentaje",
                table: "HistorialMonitoreo",
                type: "decimal(5,2)",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LatenciaEscrituraMs",
                table: "HistorialMonitoreo");

            migrationBuilder.DropColumn(
                name: "LatenciaLecturaMs",
                table: "HistorialMonitoreo");

            migrationBuilder.DropColumn(
                name: "MemoriaSqlMB",
                table: "HistorialMonitoreo");

            migrationBuilder.DropColumn(
                name: "UsoCpuPorcentaje",
                table: "HistorialMonitoreo");
        }
    }
}
