
using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.Models.ViewModels
{
    public class SnapshotBaseDatosViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        [Required(ErrorMessage = "Selecciona una base de datos.")]
        public string NombreBaseDatos { get; set; } = string.Empty;

        [Required(ErrorMessage = "Escribe el nombre del snapshot.")]
        [StringLength(128, ErrorMessage = "El nombre no puede superar los 128 caracteres.")]
        [RegularExpression(
            @"^[a-zA-Z0-9_]+$",
            ErrorMessage = "Utiliza solamente letras, números y guion bajo.")]
        public string NombreSnapshot { get; set; } = string.Empty;

        public List<string> BasesDatosDisponibles { get; set; } = new();

        public List<SnapshotRegistradoViewModel> Snapshots { get; set; } = new();

        public string? Mensaje { get; set; }

        public bool OperacionExitosa { get; set; }
    }

    public class SnapshotRegistradoViewModel
    {
        public string NombreSnapshot { get; set; } = string.Empty;

        public string NombreBaseOriginal { get; set; } = string.Empty;

        public DateTime FechaCreacion { get; set; }

        public string Estado { get; set; } = string.Empty;
    }
}
