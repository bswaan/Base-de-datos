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

        public RespaldosController(MAJDBContext context, RespaldoService respaldoService)
        {
            _context = context;
            _respaldoService = respaldoService;
        }

        // GET: /Respaldos
        public async Task<IActionResult> Index(int? idInstancia, string? tab)
        {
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

            int? instanciaActiva = idInstancia ?? instancias.FirstOrDefault()?.IdInstancia;

            var bases = new List<BaseDatosOpcionViewModel>();
            if (instanciaActiva.HasValue)
            {
                try
                {
                    bases = await _respaldoService.ObtenerBasesDeDatosAsync(instanciaActiva.Value);
                }
                catch (Exception ex)
                {
                    TempData["Error"] = $"No se pudieron consultar las bases de datos de la instancia seleccionada: {ex.Message}";
                }
            }

            var todasOperaciones = await _context.OperacionesRespaldo
                .AsNoTracking()
                .OrderByDescending(o => o.FechaInicio)
                .ToListAsync();

            var exitosas = todasOperaciones.Where(o => o.Estado == "Exitoso").ToList();
            var fallidas = todasOperaciones.Where(o => o.Estado == "Fallido").ToList();
            int totalFinalizadas = exitosas.Count + fallidas.Count;

            var viewModel = new RespaldosIndexViewModel
            {
                TabActiva = string.IsNullOrWhiteSpace(tab) ? "activas" : tab.ToLowerInvariant(),
                InstanciasDisponibles = instancias,
                IdInstanciaSeleccionada = instanciaActiva,
                BasesDisponibles = bases,
                NuevoRespaldo = new NuevoRespaldoInputModel
                {
                    IdInstancia = instanciaActiva ?? 0,
                    BaseDatos = bases.FirstOrDefault()?.Nombre ?? string.Empty
                },
                OperacionesActivas = todasOperaciones
                    .Where(o => o.Estado == "En ejecucion" || o.Estado == "Pendiente")
                    .ToList(),
                HistorialOperaciones = todasOperaciones,
                TotalOperaciones = todasOperaciones.Count,
                TotalRespaldosExitosos = exitosas.Count(o => o.TipoOperacion == "Respaldo"),
                TotalRestauracionesExitosas = exitosas.Count(o => o.TipoOperacion == "Restauracion"),
                TotalLimpiezasExitosas = exitosas.Count(o => o.TipoOperacion == "Limpieza"),
                TotalFallidas = fallidas.Count,
                TasaExitoPorcentaje = totalFinalizadas > 0
                    ? Math.Round((double)exitosas.Count / totalFinalizadas * 100, 1)
                    : 0,
                EspacioTotalRespaldadoMB = exitosas
                    .Where(o => o.TipoOperacion == "Respaldo" && o.TamanoMB.HasValue)
                    .Sum(o => o.TamanoMB!.Value),
                RespaldosCompletos = exitosas.Count(o => o.TipoOperacion == "Respaldo" && o.TipoRespaldo == "Completo"),
                RespaldosDiferenciales = exitosas.Count(o => o.TipoOperacion == "Respaldo" && o.TipoRespaldo == "Diferencial"),
                RespaldosLog = exitosas.Count(o => o.TipoOperacion == "Respaldo" && o.TipoRespaldo == "Log"),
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
        public async Task<IActionResult> CrearRespaldo(NuevoRespaldoInputModel nuevoRespaldo)
        {
            string usuario = User.Identity?.Name ?? "Administrador";

            if (!ModelState.IsValid)
            {
                TempData["Error"] = "Verifica los datos obligatorios del formulario de respaldo.";
                return RedirectToAction(nameof(Index), new { idInstancia = nuevoRespaldo.IdInstancia, tab = "activas" });
            }

            var (exito, mensaje) = await _respaldoService.EjecutarRespaldoAsync(nuevoRespaldo, usuario);

            if (exito)
                TempData["Mensaje"] = mensaje;
            else
                TempData["Error"] = mensaje;

            return RedirectToAction(nameof(Index), new { idInstancia = nuevoRespaldo.IdInstancia, tab = "historial" });
        }

        // POST: /Respaldos/Restaurar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restaurar(int idInstancia, string rutaArchivo, string baseDestino, bool confirmarRestauracion)
        {
            string usuario = User.Identity?.Name ?? "Administrador";

            if (!confirmarRestauracion)
            {
                TempData["Error"] = "Debes marcar la casilla de confirmación explícita antes de ejecutar una restauración.";
                return RedirectToAction(nameof(Index), new { idInstancia, tab = "historial" });
            }

            var (exito, mensaje) = await _respaldoService.RestaurarRespaldoAsync(idInstancia, rutaArchivo, baseDestino, usuario);

            if (exito)
                TempData["Mensaje"] = mensaje;
            else
                TempData["Error"] = mensaje;

            return RedirectToAction(nameof(Index), new { idInstancia, tab = "historial" });
        }

        // POST: /Respaldos/Limpiar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Limpiar(int idOperacion, int? idInstancia)
        {
            string usuario = User.Identity?.Name ?? "Administrador";

            var (exito, mensaje) = await _respaldoService.LimpiarRespaldoAsync(idOperacion, usuario);

            if (exito)
                TempData["Mensaje"] = mensaje;
            else
                TempData["Error"] = mensaje;

            return RedirectToAction(nameof(Index), new { idInstancia, tab = "historial" });
        }
    }
}