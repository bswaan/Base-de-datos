
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MAJ_DB.Migrations
{
    public partial class AgregarMetricasRAMyAlmacenamientoHistorial : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                IF COL_LENGTH('dbo.HistorialMonitoreo', 'AlmacenamientoAsignadoMB') IS NULL
                BEGIN
                    ALTER TABLE dbo.HistorialMonitoreo
                    ADD AlmacenamientoAsignadoMB DECIMAL(18,2) NULL;
                END;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'AlmacenamientoDisponibleMB') IS NULL
                BEGIN
                    ALTER TABLE dbo.HistorialMonitoreo
                    ADD AlmacenamientoDisponibleMB DECIMAL(18,2) NULL;
                END;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'RAMDisponibleMB') IS NULL
                BEGIN
                    ALTER TABLE dbo.HistorialMonitoreo
                    ADD RAMDisponibleMB DECIMAL(18,2) NULL;
                END;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'RAMTotalMB') IS NULL
                BEGIN
                    ALTER TABLE dbo.HistorialMonitoreo
                    ADD RAMTotalMB DECIMAL(18,2) NULL;
                END;
            ");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                IF COL_LENGTH('dbo.HistorialMonitoreo', 'AlmacenamientoAsignadoMB') IS NOT NULL
                    ALTER TABLE dbo.HistorialMonitoreo DROP COLUMN AlmacenamientoAsignadoMB;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'AlmacenamientoDisponibleMB') IS NOT NULL
                    ALTER TABLE dbo.HistorialMonitoreo DROP COLUMN AlmacenamientoDisponibleMB;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'RAMDisponibleMB') IS NOT NULL
                    ALTER TABLE dbo.HistorialMonitoreo DROP COLUMN RAMDisponibleMB;

                IF COL_LENGTH('dbo.HistorialMonitoreo', 'RAMTotalMB') IS NOT NULL
                    ALTER TABLE dbo.HistorialMonitoreo DROP COLUMN RAMTotalMB;
            ");
        }
    }
}
