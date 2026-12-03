using System.ComponentModel.DataAnnotations;
using MAJ_DB.Models;

namespace MAJ_DB.ViewModels
{
    public class UsuarioFila
    {
        public Usuario Usuario { get; set; } = null!;
        public string? Rol { get; set; }
        public DateTime? Expira { get; set; }
        public bool Vencido => Expira != null && Expira <= DateTime.UtcNow;
    }

    public class UsuarioFormViewModel
    {
        public int IdUsuario { get; set; }

        [Required(ErrorMessage = "Escribe el nombre."), StringLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "Escribe el correo."), EmailAddress(ErrorMessage = "Correo no válido."), StringLength(150)]
        public string Correo { get; set; } = string.Empty;

        // Obligatoria al crear; al editar, vacía significa no cambiarla.
        [DataType(DataType.Password)]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "Mínimo 8 caracteres.")]
        public string? Password { get; set; }

        public int IdRol { get; set; }

        [DataType(DataType.Date)]
        public DateTime? FechaExpiracion { get; set; }

        public List<int> Ver { get; set; } = new();
        public List<int> Administrar { get; set; } = new();
    }
}
