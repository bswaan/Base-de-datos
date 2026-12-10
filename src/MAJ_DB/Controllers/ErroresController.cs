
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

        public ErroresController(
            MAJDBContext context,
            ConexionServidorService conexion)
        {
            _context = context;
            _conexion = conexion;
        }

        private int IdActual =>
            int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // El administrador ve todo; los demás,
        // solo instancias con permiso vigente.
        private IQueryable<InstanciaServidor> InstanciasPermitidas()
        {
            var instancias = _context.InstanciasServidor.AsNoTracking();

            if (User.IsInRole("Administrador"))
                return instancias;

            int id = IdActual;
            var ahora = DateTime.UtcNow;

            return instancias.Where(i =>
                _context.PermisosInstancia.Any(p =>
                    p.IdUsuario == id &&
                    p.IdInstancia == i.IdInstancia &&
                    p.PuedeVer &&
                    (p.FechaExpiracion == null ||
                     p.FechaExpiracion > ahora)));
        }

        // Mostrar errores y alertas.
        public async Task<IActionResult> Index(
            string? busqueda,
            int? idInstancia)
        {
            var instancias = await InstanciasPermitidas()
                .OrderBy(i => i.Alias)
                .ToListAsync();

            var ids = instancias
                .Select(i => i.IdInstancia)
                .ToList();

            var consulta = _context.ErroresSeveros
                .AsNoTracking()
                .Where(e => ids.Contains(e.IdInstancia));

            if (idInstancia != null)
            {
                consulta = consulta.Where(
                    e => e.IdInstancia == idInstancia);
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                int.TryParse(busqueda, out int numero);

                consulta = consulta.Where(e =>
                    e.Mensaje.Contains(busqueda) ||
                    e.Origen.Contains(busqueda) ||
                    (numero != 0 && e.NumeroError == numero));
            }

            int idUsuario = IdActual;

            ViewBag.NoLeidas = await _context.Notificaciones
                .CountAsync(n =>
                    n.IdUsuario == idUsuario && !n.Leida);

            ViewBag.Instancias = instancias;
            ViewBag.Busqueda = busqueda;
            ViewBag.IdInstancia = idInstancia;

            return View(
                await consulta
                    .OrderByDescending(e => e.FechaError)
                    .Take(200)
                    .ToListAsync());
        }

        // Capturar errores desde los archivos event_file
        // de la sesión system_health.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Capturar(int idInstancia)
        {
            var instancia = await InstanciasPermitidas()
                .FirstOrDefaultAsync(i =>
                    i.IdInstancia == idInstancia && i.Activa);

            if (instancia == null)
                return NotFound();

            const string sql = @"
                DECLARE @rutaActual NVARCHAR(4000);
                DECLARE @patron NVARCHAR(4000);
                DECLARE @separador INT;

                -- Obtener la ruta del archivo event_file.
                SELECT
                    @rutaActual =
                        TRY_CAST(t.target_data AS XML).value(
                            '(/EventFileTarget/File/@name)[1]',
                            'nvarchar(4000)'
                        )
                FROM sys.dm_xe_session_targets t
                INNER JOIN sys.dm_xe_sessions s
                    ON s.address = t.event_session_address
                WHERE s.name = N'system_health'
                  AND t.target_name = N'event_file';

                IF @rutaActual IS NULL
                BEGIN
                    THROW 50001,
                        'No se encontró el archivo event_file de system_health.',
                        1;
                END;

                -- Construir el patrón para leer los archivos
                -- actuales y rotados de system_health.
                SET @separador =
                    LEN(@rutaActual) -
                    CHARINDEX('\', REVERSE(@rutaActual)) + 1;

                SET @patron =
                    LEFT(@rutaActual, @separador) +
                    N'system_health*.xel';

                -- Consultar únicamente eventos de las últimas 24 horas.
                DECLARE @desdeUtc DATETIME2 =
                    DATEADD(HOUR, -24, SYSUTCDATETIME());

                SELECT TOP (200)
                    Evento.value(
                        '(@timestamp)[1]',
                        'datetime2(7)'
                    ) AS FechaError,

                    TRY_CONVERT(INT,
                        Evento.value(
                            '(data[@name=""error_number""]/value/text())[1]',
                            'nvarchar(20)'
                        )
                    ) AS NumeroError,

                    TRY_CONVERT(INT,
                        Evento.value(
                            '(data[@name=""severity""]/value/text())[1]',
                            'nvarchar(20)'
                        )
                    ) AS Severidad,

                    Evento.value(
                        '(data[@name=""message""]/value/text())[1]',
                        'nvarchar(max)'
                    ) AS Mensaje,

                    DB_NAME(
                        TRY_CONVERT(INT,
                            Evento.value(
                                '(action[@name=""database_id""]/value/text())[1]',
                                'nvarchar(20)'
                            )
                        )
                    ) AS NombreBaseDatos

                FROM sys.fn_xe_file_target_read_file(
                    @patron,
                    NULL,
                    NULL,
                    NULL
                ) AS Archivos

                CROSS APPLY (
                    SELECT TRY_CAST(
                        Archivos.event_data AS XML
                    ) AS DatosXML
                ) AS Datos

                CROSS APPLY Datos.DatosXML.nodes(
                    '/event[@name=""error_reported""]'
                ) AS Eventos(Evento)

                WHERE Archivos.object_name = N'error_reported'
                  AND Evento.value(
                        '(@timestamp)[1]',
                        'datetime2(7)'
                      ) >= @desdeUtc

                ORDER BY FechaError DESC;
            ";

            try
            {
                var leidos = new List<ErrorSevero>();

                await using (var conexion =
                    _conexion.CrearConexion(instancia))
                {
                    await conexion.OpenAsync();

                    await using var comando =
                        new SqlCommand(sql, conexion);

                    await using var lector =
                        await comando.ExecuteReaderAsync();

                    while (await lector.ReadAsync())
                    {
                        leidos.Add(new ErrorSevero
                        {
                            IdInstancia = idInstancia,
                            Origen = "system_health",
                            FechaError = lector.GetDateTime(0),

                            NumeroError = lector.IsDBNull(1)
                                ? null
                                : lector.GetInt32(1),

                            Severidad = lector.IsDBNull(2)
                                ? null
                                : lector.GetInt32(2),

                            Mensaje = lector.IsDBNull(3)
                                ? "(sin mensaje)"
                                : lector.GetString(3),

                            NombreBaseDatos = lector.IsDBNull(4)
                                ? null
                                : lector.GetString(4)
                        });
                    }
                }

                // Obtener errores previamente registrados.
                var previos = await _context.ErroresSeveros
                    .Where(e => e.IdInstancia == idInstancia)
                    .ToListAsync();

                // Evitar duplicados, incluso si un evento aparece
                // en más de un archivo leído.
                var clavesPrevias = previos
                    .Select(e => (
                        e.FechaError,
                        e.NumeroError,
                        e.Mensaje
                    ))
                    .ToHashSet();

                var nuevos = leidos
                    .Where(e => clavesPrevias.Add((
                        e.FechaError,
                        e.NumeroError,
                        e.Mensaje
                    )))
                    .ToList();

                // Guardar los errores nuevos.
                _context.ErroresSeveros.AddRange(nuevos);

                await _context.SaveChangesAsync();

                // Identificar usuarios autorizados.
                var ahora = DateTime.UtcNow;

                var destinatarios = await _context.Usuarios
                    .Where(u => u.Activo &&
                        (
                            _context.PermisosInstancia.Any(p =>
                                p.IdUsuario == u.IdUsuario &&
                                p.IdInstancia == idInstancia &&
                                p.PuedeVer &&
                                (p.FechaExpiracion == null ||
                                 p.FechaExpiracion > ahora)
                            )
                            ||
                            _context.UsuarioRoles.Any(ur =>
                                ur.IdUsuario == u.IdUsuario &&
                                (ur.FechaExpiracion == null ||
                                 ur.FechaExpiracion > ahora) &&
                                _context.Roles.Any(r =>
                                    r.IdRol == ur.IdRol &&
                                    r.Nombre == "Administrador")
                            )
                        ))
                    .Select(u => u.IdUsuario)
                    .ToListAsync();

                // Generar notificaciones para los errores nuevos.
                foreach (var error in nuevos)
                {
                    foreach (int idUsuario in destinatarios)
                    {
                        _context.Notificaciones.Add(new Notificacion
                        {
                            IdUsuario = idUsuario,
                            IdError = error.IdError,
                            Titulo =
                                $"Error {error.NumeroError} en {instancia.Alias}"
                        });
                    }
                }

                await _context.SaveChangesAsync();

                TempData["Mensaje"] =
                    $"Captura terminada: {nuevos.Count} errores nuevos.";
            }
            catch (Exception ex) when (
                ex is SqlException ||
                ex is InvalidOperationException)
            {
                TempData["Mensaje"] =
                    "No se pudo capturar: " + ex.Message;
            }

            return RedirectToAction(
                nameof(Index),
                new { idInstancia });
        }

        // Marcar notificaciones como leídas.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarcarLeidas()
        {
            int id = IdActual;

            await _context.Notificaciones
                .Where(n => n.IdUsuario == id && !n.Leida)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(n => n.Leida, true));

            return RedirectToAction(nameof(Index));
        }
    }
}
