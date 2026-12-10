
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("Usuarios")]
    public class Usuario
    {
        [Key]
        public int IdUsuario { get; set; }

        [Required]
        [StringLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        public string Correo { get; set; } = string.Empty;

        [Required]
        [StringLength(255)]
        public string PasswordHash { get; set; } = string.Empty;

        [Column("Fecha_Registro")]
        public DateTime FechaRegistro { get; set; }

        public bool Activo { get; set; }

        // Token temporal para recuperar la contraseña.
        [StringLength(255)]
        public string? TokenRecuperacion { get; set; }

        // Fecha y hora en que vence el token.
        public DateTime? TokenExpiracion { get; set; }
    }
}
