
using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.Models.ViewModels
{
    public class CopiaBaseDatosViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        public List<string> BasesDatosDisponibles { get; set; } = new();

        [Required(ErrorMessage = "Selecciona una base de datos.")]
        public string NombreBaseDatos { get; set; } = string.Empty;

        [Required(ErrorMessage = "Escribe el nombre de la copia.")]
        [StringLength(128, ErrorMessage = "El nombre no puede superar los 128 caracteres.")]
        [RegularExpression(
            @"^[a-zA-Z0-9_]+$",
            ErrorMessage = "Utiliza solamente letras, números y guion bajo.")]
        public string NombreCopia { get; set; } = string.Empty;

        public string? Mensaje { get; set; }

        public bool OperacionExitosa { get; set; }
    }
}
