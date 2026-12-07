using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("OperacionesRespaldo")]
    public class OperacionRespaldo
    {
        [Key]
        public int IdOperacion { get; set; }

        [Required]
        public int IdInstancia { get; set; }

        [Required]
        [StringLength(100)]
        public string AliasInstancia { get; set; } = string.Empty;

        [Required]
        [StringLength(128)]
        public string BaseDatos { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string TipoOperacion { get; set; } = string.Empty;

        [StringLength(30)]
        public string? TipoRespaldo { get; set; }

        [Required]
        [StringLength(20)]
        public string TipoDestino { get; set; } = "Local";

        [StringLength(250)]
        public string? OpcionesAplicadas { get; set; }

        [Required]
        [StringLength(500)]
        public string RutaArchivo { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string Estado { get; set; } = "En ejecucion";

        [Required]
        [StringLength(100)]
        public string UsuarioSolicitante { get; set; } = string.Empty;

        public DateTime FechaInicio { get; set; }

        public DateTime? FechaFin { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TamanoMB { get; set; }

        public string? DetalleError { get; set; }
    }
}