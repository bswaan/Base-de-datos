
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MAJ_DB.Models
{
    [Table("InstanciasServidor")]
    public class InstanciaServidor
    {
        [Key]
        public int IdInstancia { get; set; }

        [Required]
        [StringLength(100)]
        public string Alias { get; set; } = string.Empty;

        [Required]
        [StringLength(255)]
        public string Servidor { get; set; } = string.Empty;

        public int Puerto { get; set; } = 1433;

        [Required]
        [StringLength(50)]
        public string Plataforma { get; set; } = "SQL Server";

        [Required]
        [StringLength(30)]
        public string TipoAutenticacion { get; set; } = "Windows";

        [StringLength(150)]
        public string? UsuarioConexion { get; set; }

        // Contraseña cifrada, nunca en texto plano.
        public string? PasswordCifrado { get; set; }

        public bool Encrypt { get; set; } = true;

        public bool TrustServerCertificate { get; set; } = false;

        public bool Activa { get; set; } = true;
public bool MonitoreoHabilitado { get; set; } = true;
        public DateTime FechaRegistro { get; set; } = DateTime.Now;

        // Etiquetas configurables para clasificar el servidor.
        [StringLength(300)]
        public string Etiquetas { get; set; } = string.Empty;
    }
}
