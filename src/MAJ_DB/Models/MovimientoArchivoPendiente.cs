
using System.ComponentModel.DataAnnotations;

namespace MAJ_DB.Models
{
    public class MovimientoArchivoPendiente
    {
        [Key]
        public int IdMovimientoArchivo { get; set; }

        [Required]
        public Guid IdMovimiento { get; set; }

        [Required]
        public int IdInstancia { get; set; }

        [Required]
        [StringLength(128)]
        public string NombreBaseDatos { get; set; } = string.Empty;

        [Required]
        [StringLength(128)]
        public string NombreLogico { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string TipoArchivo { get; set; } = string.Empty;

        [Required]
        public string RutaOriginal { get; set; } = string.Empty;

        [Required]
        public string RutaNueva { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string Estado { get; set; } = "Pendiente";

        public DateTime FechaRegistro { get; set; } = DateTime.Now;

        public DateTime? FechaFinalizacion { get; set; }
    }
}
