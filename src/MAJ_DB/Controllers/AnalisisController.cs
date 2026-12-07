using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;
using MAJ_DB.ViewModels;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class AnalisisController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly ConexionServidorService _conexion;

        public AnalisisController(MAJDBContext context, ConexionServidorService conexion)
        {
            _context = context;
            _conexion = conexion;
        }

        public async Task<IActionResult> Index(int? idInstancia, string? busqueda)
        {
            var modelo = new AnalisisViewModel
            {
                Busqueda = busqueda,
                Instancias = await _context.InstanciasServidor.AsNoTracking()
                    .Where(i => i.Activa).OrderBy(i => i.Alias).ToListAsync()
            };

            var instancia = modelo.Instancias.FirstOrDefault(i => i.IdInstancia == idInstancia)
                            ?? modelo.Instancias.FirstOrDefault();
            if (instancia == null) return View(modelo);

            modelo.IdInstancia = instancia.IdInstancia;

            modelo.Cpu = await _context.HistorialMonitoreo.AsNoTracking()
                .Where(h => h.IdInstancia == instancia.IdInstancia && h.UsoCpuPorcentaje != null)
                .OrderByDescending(h => h.FechaChequeo).Take(50).ToListAsync();
            modelo.Cpu.Reverse();

            try
            {
                await using var conexion = _conexion.CrearConexion(instancia);
                await conexion.OpenAsync();

                const string espacio = @"
                    SELECT DB_NAME(database_id),
                           SUM(CASE WHEN type = 0 THEN size ELSE 0 END) * 8 / 1024.0,
                           SUM(CASE WHEN type = 1 THEN size ELSE 0 END) * 8 / 1024.0
                    FROM sys.master_files
                    GROUP BY database_id
                    ORDER BY 1;";

                await using (var comando = new SqlCommand(espacio, conexion))
                await using (var lector = await comando.ExecuteReaderAsync())
                {
                    while (await lector.ReadAsync())
                        modelo.Espacio.Add(new EspacioBase(
                            lector.IsDBNull(0) ? "?" : lector.GetString(0),
                            Convert.ToDecimal(lector.GetValue(1)),
                            Convert.ToDecimal(lector.GetValue(2))));
                }

                // La traza predeterminada de SQL Server relaciona eventos con objetos.
                const string traza = @"
                    SELECT TOP (200) t.StartTime, e.name, t.DatabaseName, t.ObjectName, t.LoginName
                    FROM sys.traces s
                    CROSS APPLY sys.fn_trace_gettable(s.path, DEFAULT) t
                    JOIN sys.trace_events e ON e.trace_event_id = t.EventClass
                    WHERE s.is_default = 1 AND t.ObjectName IS NOT NULL
                      AND (@busqueda = N'' OR CHARINDEX(@busqueda, t.ObjectName) > 0
                           OR CHARINDEX(@busqueda, t.DatabaseName) > 0)
                    ORDER BY t.StartTime DESC;";

                await using (var comando = new SqlCommand(traza, conexion))
                {
                    comando.Parameters.AddWithValue("@busqueda", busqueda?.Trim() ?? "");
                    await using var lector = await comando.ExecuteReaderAsync();
                    string Texto(int i) => lector.IsDBNull(i) ? "" : lector.GetString(i);

                    while (await lector.ReadAsync())
                        modelo.Eventos.Add(new EventoTraza(
                            lector.GetDateTime(0), Texto(1), Texto(2), Texto(3), Texto(4)));
                }
            }
            catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException)
            {
                modelo.Error = "No se pudo consultar la instancia: " + ex.Message;
            }

            return View(modelo);
        }
    }
}
