using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MAJ_DB.Models
{
    [Table("Roles")]
    public class Rol
    {
        [Key]
        public int IdRol { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    [Table("UsuarioRoles")]
    [PrimaryKey(nameof(IdUsuario), nameof(IdRol))]
    public class UsuarioRol
    {
        public int IdUsuario { get; set; }
        public int IdRol { get; set; }
        public DateTime? FechaExpiracion { get; set; }
    }

    [Table("PermisosInstancia")]
    [PrimaryKey(nameof(IdUsuario), nameof(IdInstancia))]
    public class PermisoInstancia
    {
        public int IdUsuario { get; set; }
        public int IdInstancia { get; set; }
        public bool PuedeVer { get; set; }
        public bool PuedeAdministrar { get; set; }
        public DateTime? FechaExpiracion { get; set; }
    }

    [Table("BitacoraActividad")]
    public class Actividad
    {
        [Key]
        public long IdActividad { get; set; }
        public int? IdUsuario { get; set; }
        public string Usuario { get; set; } = string.Empty;
        public string Accion { get; set; } = string.Empty;
        public string? Detalle { get; set; }
        public DateTime Fecha { get; set; } = DateTime.UtcNow;
    }
}
