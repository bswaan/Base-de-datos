namespace MAJ_DB.ViewModels
{
    public record EspacioBase(string Nombre, decimal DatosMB, decimal LogMB);

    public record EventoTraza(DateTime Fecha, string Evento, string Base, string Objeto, string Usuario);

    public class AnalisisViewModel
    {
        public int? IdInstancia { get; set; }
        public string? Busqueda { get; set; }
        public string? Error { get; set; }
        public List<MAJ_DB.Models.InstanciaServidor> Instancias { get; set; } = new();
        public List<MAJ_DB.Models.HistorialMonitoreo> Cpu { get; set; } = new();
        public List<EspacioBase> Espacio { get; set; } = new();
        public List<EventoTraza> Eventos { get; set; } = new();
    }
}
