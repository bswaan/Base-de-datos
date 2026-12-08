
using MAJ_DB.Models;

namespace MAJ_DB.Models.ViewModels
{
    public class ServidorListadoViewModel
    {
        public InstanciaServidor Instancia { get; set; } = null!;

        public string VersionMotor { get; set; } = "No disponible";

        public string EdicionMotor { get; set; } = "No disponible";

        public int NumeroBasesDatos { get; set; }

        public decimal? HealthScore { get; set; }

        public DateTime? UltimoChequeo { get; set; }

        public string EstadoMonitoreo { get; set; } = "Sin comprobar";
        public bool PuedeAdministrar { get; set; }
    }
}
