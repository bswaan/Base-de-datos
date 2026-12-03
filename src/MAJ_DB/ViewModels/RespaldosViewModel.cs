using System.ComponentModel.DataAnnotations;
using MAJ_DB.Models;

namespace MAJ_DB.Models.ViewModels
{
    public class RespaldosIndexViewModel
    {
        public string TabActiva { get; set; } = "activas";

        // Instancias y bases disponibles para los formularios
        public List<InstanciaOpcionViewModel> InstanciasDisponibles { get; set; } = new();
        public int? IdInstanciaSeleccionada { get; set; }
        public List<BaseDatosOpcionViewModel> BasesDisponibles { get; set; } = new();

        // Formulario de Nuevo Respaldo
        public NuevoRespaldoInputModel NuevoRespaldo { get; set; } = new();

        // Listas para pestañas Activas e Historial
        public List<OperacionRespaldo> OperacionesActivas { get; set; } = new();
        public List<OperacionRespaldo> HistorialOperaciones { get; set; } = new();

        // Indicadores para pestaña Insight
        public int TotalOperaciones { get; set; }
        public int TotalRespaldosExitosos { get; set; }
        public int TotalRestauracionesExitosas { get; set; }
        public int TotalLimpiezasExitosas { get; set; }
        public int TotalFallidas { get; set; }
        public double TasaExitoPorcentaje { get; set; }
        public decimal EspacioTotalRespaldadoMB { get; set; }
        public int RespaldosCompletos { get; set; }
        public int RespaldosDiferenciales { get; set; }
        public int RespaldosLog { get; set; }
        public DateTime? UltimoRespaldoExitoso { get; set; }
    }

    public class InstanciaOpcionViewModel
    {
        public int IdInstancia { get; set; }
        public string Alias { get; set; } = string.Empty;
        public string Servidor { get; set; } = string.Empty;
    }

    public class BaseDatosOpcionViewModel
    {
        public string Nombre { get; set; } = string.Empty;
        public string ModeloRecuperacion { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
    }

    public class NuevoRespaldoInputModel
    {
        [Required(ErrorMessage = "Selecciona una instancia de SQL Server.")]
        public int IdInstancia { get; set; }

        [Required(ErrorMessage = "Selecciona una base de datos.")]
        public string BaseDatos { get; set; } = string.Empty;

        [Required]
        public string TipoDestino { get; set; } = "Local"; // Local | Remoto

        [StringLength(400)]
        public string? RutaPersonalizada { get; set; }

        [Required]
        public string TipoRespaldo { get; set; } = "Completo"; // Completo | Diferencial | Log

        public bool UsarCompresion { get; set; }
        public bool TruncarLog { get; set; }
        public bool CopyOnly { get; set; }
        public bool UsarCifrado { get; set; }

        [StringLength(128)]
        public string? NombreCertificadoCifrado { get; set; }
    }
}