
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Models.ViewModels;
using MAJ_DB.Services;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class RespaldosController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly RespaldoService _respaldoService;
        private readonly ILogger<RespaldosController> _logger;

        public RespaldosController(
            MAJDBContext context,
            RespaldoService respaldoService,
            ILogger<RespaldosController> logger)
        {
            _context = context;
            _respaldoService = respaldoService;
            _logger = logger;
        }

        // GET: /Respaldos
        [HttpGet]
        public async Task<IActionResult> Index(int? idInstancia, string? tab)
        {
            // Solo se obtienen las instancias activas que el usuario
            // tiene permitido consultar mediante el filtro global.
            var instancias = await _context.InstanciasServidor
                .AsNoTracking()
                .Where(s => s.Activa)
                .OrderBy(s => s.Alias)
                .Select(s => new InstanciaOpcionViewModel
                {
                    IdInstancia = s.IdInstancia,
                    Alias = s.Alias,
                    Servidor = s.Servidor
                })
                .ToListAsync();

            // Validar que la instancia solicitada esté disponible.
            int? instanciaActiva = null;

            if (idInstancia.HasValue &&
                instancias.Any(i => i.IdInstancia == idInstancia.Value))
            {
                instanciaActiva = idInstancia.Value;
            }
            else
            {
                instanciaActiva = instancias.FirstOrDefault()?.IdInstancia;

                if (idInstancia.HasValue)
                {
                    TempData["Error"] =
                        "La instancia seleccionada no existe, está inactiva o no tienes permiso para consultarla.";
                }
            }

            // Validar el nombre de la pestaña.
            string tabActiva = (tab ?? "activas").ToLowerInvariant();

            if (tabActiva != "activas" &&
                tabActiva != "historial" &&
                tabActiva != "insight")
            {
                tabActiva = "activas";
            }

            var bases = new List<BaseDatosOpcionViewModel>();

            if (instanciaActiva.HasValue)
            {
                try
                {
                    bases = await _respaldoService
                        .ObtenerBasesDeDatosAsync(instanciaActiva.Value);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error al consultar las bases de datos de la instancia {IdInstancia}",
                        instanciaActiva.Value);

                    TempData["Error"] =
                        "No fue posible consultar las bases de datos de la instancia seleccionada.";
                }
            }

            // Consultar las operaciones visibles para el usuario.
            var todasOperaciones = await _context.OperacionesRespaldo
                .AsNoTracking()
                .OrderByDescending(o => o.FechaInicio)
                .ToListAsync();

            var exitosas = todasOperaciones
                .Where(o => o.Estado == "Exitoso")
                .ToList();

            var fallidas = todasOperaciones
                .Where(o => o.Estado == "Fallido")
                .ToList();

            int totalFinalizadas = exitosas.Count + fallidas.Count;

            var viewModel = new RespaldosIndexViewModel
            {
                TabActiva = tabActiva,

                InstanciasDisponibles = instancias,

                IdInstanciaSeleccionada = instanciaActiva,

                BasesDisponibles = bases,

                NuevoRespaldo = new NuevoRespaldoInputModel
                {
                    IdInstancia = instanciaActiva ?? 0,
                    BaseDatos = bases.FirstOrDefault()?.Nombre ?? string.Empty
                },

                OperacionesActivas = todasOperaciones
                    .Where(o =>
                        o.Estado == "En ejecucion" ||
                        o.Estado == "Pendiente")
                    .ToList(),

                HistorialOperaciones = todasOperaciones,

                TotalOperaciones = todasOperaciones.Count,

                TotalRespaldosExitosos = exitosas.Count(
                    o => o.TipoOperacion == "Respaldo"),

                TotalRestauracionesExitosas = exitosas.Count(
                    o => o.TipoOperacion == "Restauracion"),

                TotalLimpiezasExitosas = exitosas.Count(
                    o => o.TipoOperacion == "Limpieza"),

                TotalFallidas = fallidas.Count,

                TasaExitoPorcentaje = totalFinalizadas > 0
                    ? Math.Round(
                        (double)exitosas.Count / totalFinalizadas * 100,
                        1)
                    : 0,

                EspacioTotalRespaldadoMB = exitosas
                    .Where(o =>
                        o.TipoOperacion == "Respaldo" &&
                        o.TamanoMB.HasValue)
                    .Sum(o => o.TamanoMB!.Value),

                RespaldosCompletos = exitosas.Count(o =>
                    o.TipoOperacion == "Respaldo" &&
                    o.TipoRespaldo == "Completo"),

                RespaldosDiferenciales = exitosas.Count(o =>
                    o.TipoOperacion == "Respaldo" &&
                    o.TipoRespaldo == "Diferencial"),

                RespaldosLog = exitosas.Count(o =>
                    o.TipoOperacion == "Respaldo" &&
                    o.TipoRespaldo == "Log"),

                UltimoRespaldoExitoso = exitosas
                    .Where(o => o.TipoOperacion == "Respaldo")
                    .OrderByDescending(o => o.FechaFin ?? o.FechaInicio)
                    .Select(o => o.FechaFin ?? o.FechaInicio)
                    .FirstOrDefault()
            };

            return View(viewModel);
        }

        // POST: /Respaldos/CrearRespaldo
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearRespaldo(
            NuevoRespaldoInputModel nuevoRespaldo)
        {
            string usuario = User.Identity?.Name ?? "Usuario";

            if (!ModelState.IsValid)
            {
                TempData["Error"] =
                    "Verifica los datos obligatorios del formulario de respaldo.";

                return RedirectToAction(
                    nameof(Index),
                    new
                    {
                        idInstancia = nuevoRespaldo.IdInstancia,
                        tab = "activas"
                    });
            }

            // Verificar que la instancia exista, esté activa y sea visible
            // para el usuario actual.
            bool instanciaValida = await _context.InstanciasServidor
                .AnyAsync(s =>
                    s.IdInstancia == nuevoRespaldo.IdInstancia &&
                    s.Activa);

            if (!instanciaValida)
            {
                TempData["Error"] =
                    "La instancia seleccionada no existe, está inactiva o no tienes acceso a ella.";

                return RedirectToAction(nameof(Index));
            }

            try
            {
                var (exito, mensaje) =
                    await _respaldoService.EjecutarRespaldoAsync(
                        nuevoRespaldo,
                        usuario);

                if (exito)
                {
                    TempData["Mensaje"] = mensaje;
                }
                else
                {
                    TempData["Error"] = mensaje;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al ejecutar respaldo en la instancia {IdInstancia}",
                    nuevoRespaldo.IdInstancia);

                TempData["Error"] =
                    "Ocurrió un error inesperado al ejecutar el respaldo.";
            }

            return RedirectToAction(
                nameof(Index),
                new
                {
                    idInstancia = nuevoRespaldo.IdInstancia,
                    tab = "historial"
                });
        }

        // POST: /Respaldos/Restaurar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restaurar(
            int idInstancia,
            string rutaArchivo,
            string baseDestino,
            bool confirmarRestauracion)
        {
            string usuario = User.Identity?.Name ?? "Usuario";

            if (!confirmarRestauracion)
            {
                TempData["Error"] =
                    "Debes confirmar explícitamente la restauración.";

                return RedirectToAction(
                    nameof(Index),
                    new { idInstancia, tab = "activas" });
            }

            if (idInstancia <= 0 ||
                string.IsNullOrWhiteSpace(rutaArchivo) ||
                string.IsNullOrWhiteSpace(baseDestino))
            {
                TempData["Error"] =
                    "Debes proporcionar una instancia, una ruta de respaldo y un nombre de base de datos destino.";

                return RedirectToAction(
                    nameof(Index),
                    new { idInstancia, tab = "activas" });
            }

            // Este filtro global debe limitar la consulta a instancias
            // que el usuario puede ver. El PermisosFilter también debe
            // exigir PuedeAdministrar para esta operación POST.
            bool instanciaValida = await _context.InstanciasServidor
                .AnyAsync(s =>
                    s.IdInstancia == idInstancia &&
                    s.Activa);

            if (!instanciaValida)
            {
                TempData["Error"] =
                    "No tienes acceso a la instancia seleccionada o ya no está activa.";

                return RedirectToAction(nameof(Index));
            }

            // La restauración implementada en el servicio admite .bak.
            if (!string.Equals(
                    System.IO.Path.GetExtension(rutaArchivo.Trim()),
                    ".bak",
                    StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] =
                    "El archivo seleccionado no es un respaldo .bak válido para esta operación.";

                return RedirectToAction(
                    nameof(Index),
                    new { idInstancia, tab = "activas" });
            }

            try
            {
                var (exito, mensaje) =
                    await _respaldoService.RestaurarRespaldoAsync(
                        idInstancia,
                        rutaArchivo.Trim(),
                        baseDestino.Trim(),
                        usuario);

                if (exito)
                {
                    TempData["Mensaje"] = mensaje;
                }
                else
                {
                    TempData["Error"] = mensaje;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al restaurar respaldo en la instancia {IdInstancia}",
                    idInstancia);

                TempData["Error"] =
                    "Ocurrió un error inesperado al restaurar la base de datos.";
            }

            return RedirectToAction(
                nameof(Index),
                new { idInstancia, tab = "historial" });
        }

        // POST: /Respaldos/Limpiar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Limpiar(
            int idOperacion,
            int? idInstancia)
        {
            string usuario = User.Identity?.Name ?? "Usuario";

            if (idOperacion <= 0)
            {
                TempData["Error"] =
                    "El identificador de la operación no es válido.";

                return RedirectToAction(nameof(Index));
            }

            // Obtener la operación desde la base de datos.
            // No se confía en el idInstancia recibido del formulario.
            var operacion = await _context.OperacionesRespaldo
                .AsNoTracking()
                .FirstOrDefaultAsync(o =>
                    o.IdOperacion == idOperacion);

            if (operacion == null)
            {
                TempData["Error"] =
                    "La operación no existe o no tienes permiso para consultarla.";

                return RedirectToAction(nameof(Index));
            }

            // La instancia real se obtiene del registro de la operación.
            int instanciaReal = operacion.IdInstancia;

            // Evitar limpiar registros que no corresponden a un respaldo.
            if (operacion.TipoOperacion != "Respaldo" ||
                operacion.Estado != "Exitoso")
            {
                TempData["Error"] =
                    "Solo se pueden limpiar archivos de respaldos exitosos.";

                return RedirectToAction(
                    nameof(Index),
                    new
                    {
                        idInstancia = instanciaReal,
                        tab = "historial"
                    });
            }

            try
            {
                var (exito, mensaje) =
                    await _respaldoService.LimpiarRespaldoAsync(
                        idOperacion,
                        usuario);

                if (exito)
                {
                    TempData["Mensaje"] = mensaje;
                }
                else
                {
                    TempData["Error"] = mensaje;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al limpiar el respaldo de la operación {IdOperacion}",
                    idOperacion);

                TempData["Error"] =
                    "Ocurrió un error inesperado al limpiar el respaldo.";
            }

            return RedirectToAction(
                nameof(Index),
                new
                {
                    idInstancia = instanciaReal,
                    tab = "historial"
                });
        }
    }
}
