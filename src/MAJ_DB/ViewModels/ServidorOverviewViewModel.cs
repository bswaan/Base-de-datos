
namespace MAJ_DB.Models.ViewModels
{
    public class ServidorOverviewViewModel
    {
        public int IdInstancia { get; set; }
        public string Alias { get; set; } = string.Empty;
        public string Servidor { get; set; } = string.Empty;

        // Información general
        public string Plataforma { get; set; } = string.Empty;
        public string VersionMotor { get; set; } = string.Empty;
        public string SistemaOperativo { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public string DireccionIP { get; set; } = string.Empty;
        public DateTime? HoraArranque { get; set; }

        // CPU
        public int? ProcesadoresLogicos { get; set; }
        public int? PlanificadoresCPU { get; set; }
        public decimal? PorcentajeUsoCPU { get; set; }

        // Memoria
        public decimal? RAMTotalMB { get; set; }
        public decimal? RAMDisponibleMB { get; set; }
        public decimal? RAMUtilizadaSQLServerMB { get; set; }

        // Almacenamiento
        public decimal? AlmacenamientoAsignadoMB { get; set; }
        public decimal? AlmacenamientoDisponibleMB { get; set; }
        public decimal? AlmacenamientoUtilizadoMB { get; set; }

        // Monitoreo
        public DateTime? UltimoChequeo { get; set; }
        public string EstadoMonitoreo { get; set; } = "Sin comprobar";

        // Salud
        public decimal? HealthScore { get; set; }

        // Capacity Planning: IO Stall
        public decimal? LatenciaLecturaMs { get; set; }
        public decimal? LatenciaEscrituraMs { get; set; }

        // Porcentajes de utilización
        public decimal? PorcentajeRAMUtilizada { get; set; }
        public decimal? PorcentajeAlmacenamientoUtilizado { get; set; }

        // Semáforos
        public string EstadoCPU { get; set; } = "Sin datos";
        public string EstadoRAM { get; set; } = "Sin datos";
        public string EstadoAlmacenamiento { get; set; } = "Sin datos";
        public string EstadoIO { get; set; } = "Sin datos";
    }
}
