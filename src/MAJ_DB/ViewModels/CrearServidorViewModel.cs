
using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.ViewModels
{
    public class CrearServidorViewModel
    {
        [Required(ErrorMessage = "El alias es obligatorio.")]
        [StringLength(100)]
        public string Alias { get; set; } = string.Empty;

        [Required(ErrorMessage = "La dirección del servidor es obligatoria.")]
        [StringLength(255)]
        public string Servidor { get; set; } = string.Empty;

        [Range(1, 65535, ErrorMessage = "El puerto debe estar entre 1 y 65535.")]
        public int Puerto { get; set; } = 1433;

        [Required]
        public string Plataforma { get; set; } = "SQL Server";

        [Required]
        public string TipoAutenticacion { get; set; } = "Windows";

        public string? UsuarioConexion { get; set; }

        public string? Password { get; set; }

        public bool Encrypt { get; set; } = true;

        public bool TrustServerCertificate { get; set; } = false;

        [StringLength(300, ErrorMessage = "Las etiquetas no pueden superar los 300 caracteres.")]
        public string Etiquetas { get; set; } = string.Empty;
    }
}
