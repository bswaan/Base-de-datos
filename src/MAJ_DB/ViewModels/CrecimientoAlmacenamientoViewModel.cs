
namespace MAJ_DB.Models.ViewModels
{
    public class CrecimientoAlmacenamientoViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        public string NombreBaseDatos { get; set; } = string.Empty;

        public List<string> BasesDatosDisponibles { get; set; } = new();

        public List<MedicionAlmacenamientoViewModel> Mediciones { get; set; } = new();

        public decimal? CrecimientoMB { get; set; }

        public decimal? CrecimientoPromedioDiarioMB { get; set; }

        public decimal? Proyeccion30DiasMB { get; set; }

        public string EstadoProyeccion { get; set; } = "Sin datos suficientes";
    }

    public class MedicionAlmacenamientoViewModel
    {
        public DateTime FechaRegistro { get; set; }

        public decimal TamanoMB { get; set; }

        public decimal EspacioUtilizadoMB { get; set; }

        public decimal EspacioLibreMB { get; set; }
    }
}
