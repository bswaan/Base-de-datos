
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("HistorialAlmacenamiento")]
    public class HistorialAlmacenamiento
    {
        [Key]
        public int IdHistorialAlmacenamiento { get; set; }

        [Required]
        public int IdInstancia { get; set; }

        [Required]
        [StringLength(128)]
        public string NombreBaseDatos { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal TamanoMB { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal EspacioUtilizadoMB { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal EspacioLibreMB { get; set; }

        public DateTime FechaRegistro { get; set; } = DateTime.Now;

        [ForeignKey(nameof(IdInstancia))]
        public InstanciaServidor? InstanciaServidor { get; set; }
    }
}
