
namespace MAJ_DB.Models.ViewModels
{
    public class ExplorarSnapshotViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        public string NombreSnapshot { get; set; } = string.Empty;

        public string NombreBaseOriginal { get; set; } = string.Empty;

        public List<TablaSnapshotViewModel> Tablas { get; set; } = new();
    }

    public class TablaSnapshotViewModel
    {
        public string Esquema { get; set; } = string.Empty;

        public string NombreTabla { get; set; } = string.Empty;
    }

    public class DatosTablaSnapshotViewModel
    {
        public int IdInstancia { get; set; }

        public string AliasServidor { get; set; } = string.Empty;

        public string NombreSnapshot { get; set; } = string.Empty;

        public string NombreBaseOriginal { get; set; } = string.Empty;

        public string Esquema { get; set; } = string.Empty;

        public string NombreTabla { get; set; } = string.Empty;

        public List<string> Columnas { get; set; } = new();

        public List<List<string?>> Registros { get; set; } = new();
    }
}
