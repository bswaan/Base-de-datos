using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("ConsultasOptimizadas")]
    public class ConsultaOptimizada
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string InstanciaNombre { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string BaseDatos { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        public string NombreObjeto { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        public string TipoObjeto { get; set; } = string.Empty;

        [Required]
        public string ConsultaOriginal { get; set; } = string.Empty;

        [Required]
        [StringLength(500)]
        public string HallazgoHeuristico { get; set; } = string.Empty;

        [Required]
        public string SugerenciaOptimizacion { get; set; } = string.Empty;

        [Column(TypeName = "decimal(5,2)")]
        public decimal PorcentajeMejoraEstimada { get; set; }

        [Required]
        [StringLength(100)]
        public string TipoMetrica { get; set; } = "Estimación heurística";

        public DateTime FechaAnalisis { get; set; } = DateTime.Now;
    }
}