
using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.Models.ViewModels
{
    public class MoverArchivosViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        [Required(ErrorMessage = "Selecciona una base de datos.")]
        public string NombreBaseDatos { get; set; } = string.Empty;

        [Required(ErrorMessage = "Indica la carpeta de destino.")]
        public string CarpetaDestino { get; set; } = @"C:\SQLData";

        public List<string> BasesDatosDisponibles { get; set; } = new();

        public List<ArchivoMoverViewModel> Archivos { get; set; } = new();

        public bool OperacionExitosa { get; set; }

        public bool OperacionPreparada { get; set; }

        public string? Mensaje { get; set; }
    }

    public class ArchivoMoverViewModel
    {
        public string NombreLogico { get; set; } = string.Empty;

        public string TipoArchivo { get; set; } = string.Empty;

        public string RutaActual { get; set; } = string.Empty;

        public string NuevaRuta { get; set; } = string.Empty;
    }
}
