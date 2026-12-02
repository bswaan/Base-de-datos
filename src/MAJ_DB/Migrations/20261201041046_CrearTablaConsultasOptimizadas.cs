
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MAJ_DB.Migrations
{
    public partial class CrearTablaConsultasOptimizadas : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConsultasOptimizadas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),

                    InstanciaNombre = table.Column<string>(
                        type: "nvarchar(100)", maxLength: 100, nullable: false),

                    BaseDatos = table.Column<string>(
                        type: "nvarchar(100)", maxLength: 100, nullable: false),

                    NombreObjeto = table.Column<string>(
                        type: "nvarchar(200)", maxLength: 200, nullable: false),

                    TipoObjeto = table.Column<string>(
                        type: "nvarchar(50)", maxLength: 50, nullable: false),

                    ConsultaOriginal = table.Column<string>(
                        type: "nvarchar(max)", nullable: false),

                    HallazgoHeuristico = table.Column<string>(
                        type: "nvarchar(500)", maxLength: 500, nullable: false),

                    SugerenciaOptimizacion = table.Column<string>(
                        type: "nvarchar(max)", nullable: false),

                    PorcentajeMejoraEstimada = table.Column<decimal>(
                        type: "decimal(5,2)", nullable: false),

                    TipoMetrica = table.Column<string>(
                        type: "nvarchar(100)", maxLength: 100, nullable: false),

                    FechaAnalisis = table.Column<DateTime>(
                        type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsultasOptimizadas", x => x.Id);
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsultasOptimizadas");
        }
    }
}
