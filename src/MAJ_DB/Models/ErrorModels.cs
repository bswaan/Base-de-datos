using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("ErroresSeveros")]
    public class ErrorSevero
    {
        [Key]
        public long IdError { get; set; }
        public int IdInstancia { get; set; }
        public string Origen { get; set; } = string.Empty;
        public int? NumeroError { get; set; }
        public int? Severidad { get; set; }
        public string? NombreBaseDatos { get; set; }
        public string? NombreObjeto { get; set; }
        public string Mensaje { get; set; } = string.Empty;
        public DateTime FechaError { get; set; }
    }

    [Table("Notificaciones")]
    public class Notificacion
    {
        [Key]
        public long IdNotificacion { get; set; }
        public int IdUsuario { get; set; }
        public long? IdError { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public bool Leida { get; set; }
        public DateTime Fecha { get; set; } = DateTime.UtcNow;
    }
}
