
namespace MAJ_DB.ViewModels
{
    public class MetricasRendimientoViewModel
    {
        // CPU
        public decimal? UsoCpuPorcentaje { get; set; }

        // Memoria
        public decimal? MemoriaSqlMB { get; set; }
        public decimal? RAMTotalMB { get; set; }
        public decimal? RAMDisponibleMB { get; set; }

        // Almacenamiento
        public decimal? AlmacenamientoAsignadoMB { get; set; }
        public decimal? AlmacenamientoDisponibleMB { get; set; }

        // Latencias
        public decimal? LatenciaLecturaMs { get; set; }
        public decimal? LatenciaEscrituraMs { get; set; }

        public DateTime FechaMedicion { get; set; }
    }
}
