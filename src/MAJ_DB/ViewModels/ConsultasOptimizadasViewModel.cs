using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.ViewModels
{
    public class ConsultasOptimizadasViewModel
    {
        [StringLength(128, ErrorMessage = "El nombre de la base de datos no puede superar los 128 caracteres.")]
        public string? BaseSeleccionada { get; set; }

        [StringLength(100, ErrorMessage = "El texto de búsqueda es demasiado largo.")]
        public string? Busqueda { get; set; }

        public List<string> BasesDisponibles { get; set; } = new();
        public List<ConsultaResultadoItemViewModel> Resultados { get; set; } = new();
    }

    public class ConsultaResultadoItemViewModel
    {
        public int Id { get; set; }
        public string NombreObjeto { get; set; } = string.Empty;
        public string BaseDatos { get; set; } = string.Empty;
        public string TipoObjeto { get; set; } = string.Empty;
        public decimal PorcentajeMejoraEstimada { get; set; }
        public string EtiquetaMejora { get; set; } = "No disponible";
        public string TipoMetrica { get; set; } = "Sin hallazgos";
        public bool TieneHallazgos { get; set; }
        public string HallazgoHeuristico { get; set; } = string.Empty;
        public string ConsultaOriginal { get; set; } = string.Empty;
        public string SugerenciaOptimizacion { get; set; } = string.Empty;
        public DateTime FechaAnalisis { get; set; }
    }
}