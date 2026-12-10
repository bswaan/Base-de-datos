
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("HistorialMonitoreo")]
    public class HistorialMonitoreo
    {
        [Key]
        public int IdHistorial { get; set; }

        [Required]
        public int IdInstancia { get; set; }

        [ForeignKey(nameof(IdInstancia))]
        public InstanciaServidor InstanciaServidor { get; set; } = null!;

        [Required]
        [StringLength(20)]
        public string Estado { get; set; } = "Desconectado";

        public DateTime FechaChequeo { get; set; } = DateTime.Now;

        [Column(TypeName = "decimal(5,2)")]
        public decimal? HealthScore { get; set; }

        // Métricas de rendimiento de SQL Server.

        [Column(TypeName = "decimal(5,2)")]
        public decimal? UsoCpuPorcentaje { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? MemoriaSqlMB { get; set; }
        [Column(TypeName = "decimal(18,2)")]
public decimal? RAMTotalMB { get; set; }

[Column(TypeName = "decimal(18,2)")]
public decimal? RAMDisponibleMB { get; set; }

[Column(TypeName = "decimal(18,2)")]
public decimal? AlmacenamientoAsignadoMB { get; set; }

[Column(TypeName = "decimal(18,2)")]
public decimal? AlmacenamientoDisponibleMB { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? LatenciaLecturaMs { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? LatenciaEscrituraMs { get; set; }

    }
    
}
