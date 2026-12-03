using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class ErroresController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly ConexionServidorService _conexion;

        public ErroresController(MAJDBContext context, ConexionServidorService conexion)
        {
            _context = context;
            _conexion = conexion;
        }

        private int IdActual => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // El administrador ve todo; los demás, solo instancias con permiso vigente.
        private IQueryable<InstanciaServidor> InstanciasPermitidas()
        {
            var instancias = _context.InstanciasServidor.AsNoTracking();
            if (User.IsInRole("Administrador")) return instancias;

            int id = IdActual;
            var ahora = DateTime.UtcNow;
            return instancias.Where(i => _context.PermisosInstancia.Any(p =>
                p.IdUsuario == id && p.IdInstancia == i.IdInstancia && p.PuedeVer &&
                (p.FechaExpiracion == null || p.FechaExpiracion > ahora)));
        }

        public async Task<IActionResult> Index(string? busqueda, int? idInstancia)
        {
            var instancias = await InstanciasPermitidas().OrderBy(i => i.Alias).ToListAsync();
            var ids = instancias.Select(i => i.IdInstancia).ToList();

            var consulta = _context.ErroresSeveros.AsNoTracking()
                .Where(e => ids.Contains(e.IdInstancia));

            if (idInstancia != null)
                consulta = consulta.Where(e => e.IdInstancia == idInstancia);

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                int.TryParse(busqueda, out int numero);
                consulta = consulta.Where(e => e.Mensaje.Contains(busqueda) ||
                    e.Origen.Contains(busqueda) || (numero != 0 && e.NumeroError == numero));
            }

            int idUsuario = IdActual;
            ViewBag.NoLeidas = await _context.Notificaciones
                .CountAsync(n => n.IdUsuario == idUsuario && !n.Leida);
            ViewBag.Instancias = instancias;
            ViewBag.Busqueda = busqueda;
            ViewBag.IdInstancia = idInstancia;

            return View(await consulta.OrderByDescending(e => e.FechaError).Take(200).ToListAsync());
        }

        // Lee los errores que la sesión system_health de SQL Server conserva en memoria.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Capturar(int idInstancia)
        {
            var instancia = await InstanciasPermitidas()
                .FirstOrDefaultAsync(i => i.IdInstancia == idInstancia && i.Activa);
            if (instancia == null) return NotFound();

            const string sql = @"
                SELECT TOP (200)
                    x.value('(@timestamp)[1]', 'datetime2'),
                    x.value('(data[@name=""error_number""]/value)[1]', 'int'),
                    x.value('(data[@name=""severity""]/value)[1]', 'int'),
                    x.value('(data[@name=""message""]/value)[1]', 'nvarchar(max)'),
                    DB_NAME(x.value('(action[@name=""database_id""]/value)[1]', 'int'))
                FROM (
                    SELECT CAST(t.target_data AS xml) AS datos
                    FROM sys.dm_xe_session_targets t
                    JOIN sys.dm_xe_sessions s ON s.address = t.event_session_address
                    WHERE s.name = N'system_health' AND t.target_name = N'ring_buffer'
                ) q
                CROSS APPLY q.datos.nodes('RingBufferTarget/event[@name=""error_reported""]') n(x)
                ORDER BY 1 DESC;";

            try
            {
                var leidos = new List<ErrorSevero>();

                await using (var conexion = _conexion.CrearConexion(instancia))
                {
                    await conexion.OpenAsync();
                    await using var comando = new SqlCommand(sql, conexion);
                    await using var lector = await comando.ExecuteReaderAsync();

                    while (await lector.ReadAsync())
                        leidos.Add(new ErrorSevero
                        {
                            IdInstancia = idInstancia,
                            Origen = "system_health",
                            FechaError = lector.GetDateTime(0),
                            NumeroError = lector.IsDBNull(1) ? null : lector.GetInt32(1),
                            Severidad = lector.IsDBNull(2) ? null : lector.GetInt32(2),
                            Mensaje = lector.IsDBNull(3) ? "(sin mensaje)" : lector.GetString(3),
                            NombreBaseDatos = lector.IsDBNull(4) ? null : lector.GetString(4)
                        });
                }

                var previos = await _context.ErroresSeveros
                    .Where(e => e.IdInstancia == idInstancia).ToListAsync();
                var nuevos = leidos.Where(n => !previos.Any(p =>
                    p.FechaError == n.FechaError && p.NumeroError == n.NumeroError &&
                    p.Mensaje == n.Mensaje)).ToList();

                _context.ErroresSeveros.AddRange(nuevos);
                await _context.SaveChangesAsync();

                var ahora = DateTime.UtcNow;
                var destinatarios = await _context.Usuarios.Where(u => u.Activo &&
                    (_context.PermisosInstancia.Any(p => p.IdUsuario == u.IdUsuario &&
                         p.IdInstancia == idInstancia && p.PuedeVer &&
                         (p.FechaExpiracion == null || p.FechaExpiracion > ahora)) ||
                     _context.UsuarioRoles.Any(ur => ur.IdUsuario == u.IdUsuario &&
                         (ur.FechaExpiracion == null || ur.FechaExpiracion > ahora) &&
                         _context.Roles.Any(r => r.IdRol == ur.IdRol && r.Nombre == "Administrador"))))
                    .Select(u => u.IdUsuario).ToListAsync();

                foreach (var error in nuevos)
                    foreach (int idUsuario in destinatarios)
                        _context.Notificaciones.Add(new Notificacion
                        {
                            IdUsuario = idUsuario,
                            IdError = error.IdError,
                            Titulo = $"Error {error.NumeroError} en {instancia.Alias}"
                        });

                await _context.SaveChangesAsync();
                TempData["Mensaje"] = $"Captura terminada: {nuevos.Count} errores nuevos.";
            }
            catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException)
            {
                TempData["Mensaje"] = "No se pudo capturar: " + ex.Message;
            }

            return RedirectToAction(nameof(Index), new { idInstancia });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarcarLeidas()
        {
            int id = IdActual;
            await _context.Notificaciones.Where(n => n.IdUsuario == id && !n.Leida)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.Leida, true));
            return RedirectToAction(nameof(Index));
        }
    }
}
