
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MAJ_DB.Migrations
{
    public partial class CrearTablaInstanciasServidor : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InstanciasServidor",
                columns: table => new
                {
                    IdInstancia = table.Column<int>(
                        type: "int",
                        nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),

                    Alias = table.Column<string>(
                        type: "nvarchar(100)",
                        maxLength: 100,
                        nullable: false),

                    Servidor = table.Column<string>(
                        type: "nvarchar(255)",
                        maxLength: 255,
                        nullable: false),

                    Puerto = table.Column<int>(
                        type: "int",
                        nullable: false),

                    Plataforma = table.Column<string>(
                        type: "nvarchar(50)",
                        maxLength: 50,
                        nullable: false),

                    TipoAutenticacion = table.Column<string>(
                        type: "nvarchar(30)",
                        maxLength: 30,
                        nullable: false),

                    UsuarioConexion = table.Column<string>(
                        type: "nvarchar(150)",
                        maxLength: 150,
                        nullable: true),

                    PasswordCifrado = table.Column<string>(
                        type: "nvarchar(max)",
                        nullable: true),

                    Encrypt = table.Column<bool>(
                        type: "bit",
                        nullable: false),

                    TrustServerCertificate = table.Column<bool>(
                        type: "bit",
                        nullable: false),

                    Activa = table.Column<bool>(
                        type: "bit",
                        nullable: false),

                    FechaRegistro = table.Column<DateTime>(
                        type: "datetime2",
                        nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "PK_InstanciasServidor",
                        x => x.IdInstancia);
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstanciasServidor");
        }
    }
}
