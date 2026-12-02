
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;
using MAJ_DB.Models;
using MAJ_DB.Models.ViewModels;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class MonitoreoController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly ConexionServidorService _conexionService;
        private readonly HealthScoreService _healthScoreService;

        public MonitoreoController(
            MAJDBContext context,
            ConexionServidorService conexionService,
            HealthScoreService healthScoreService)
        {
            _context = context;
            _conexionService = conexionService;
            _healthScoreService = healthScoreService;
        }

        public async Task<IActionResult> Index()
        {
            var historial = await _context.HistorialMonitoreo
                .Include(h => h.InstanciaServidor)
                .AsNoTracking()
                .OrderByDescending(h => h.FechaChequeo)
                .Take(100)
                .ToListAsync();

            var instancias = await _context.InstanciasServidor
                .Where(i => i.Activa && i.MonitoreoHabilitado)
                .AsNoTracking()
                .OrderBy(i => i.Alias)
                .ToListAsync();

            ViewBag.Instancias = instancias;
            ViewBag.TotalRegistros = historial.Count;
            ViewBag.Conectados = historial.Count(
                h => h.Estado == "Conectado");
            ViewBag.Desconectados = historial.Count(
                h => h.Estado == "Desconectado");

            return View(historial);
        }

        // Prueba temporal de obtención de métricas.
        [HttpGet]
        public async Task<IActionResult> ProbarMetricas(int id)
        {
            var instancia = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(i =>
                    i.IdInstancia == id &&
                    i.Activa &&
                    i.MonitoreoHabilitado);

            if (instancia == null)
            {
                return NotFound(
                    "Instancia no encontrada o monitoreo deshabilitado.");
            }

            try
            {
                var metricas = await _conexionService
                    .ObtenerMetricasAsync(instancia);

                return Json(new
                {
                    exito = true,
                    instancia = instancia.Alias,
                    metricas
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    exito = false,
                    instancia = instancia.Alias,
                    mensaje = ex.Message
                });
            }
        }

        // Registrar métricas de una instancia específica.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarMetricas(int id)
        {
            var instancia = await _context.InstanciasServidor
                .FirstOrDefaultAsync(i =>
                    i.IdInstancia == id &&
                    i.Activa &&
                    i.MonitoreoHabilitado);

            if (instancia == null)
            {
                TempData["Error"] =
                    "La instancia no existe o tiene el monitoreo deshabilitado.";

                return RedirectToAction(nameof(Index));
            }

            try
            {
                var metricas = await _conexionService
                    .ObtenerMetricasAsync(instancia);

                // Preparar los datos para calcular el Health Score.
                var servidor = new ServidorOverviewViewModel
                {
                    EstadoMonitoreo = "Conectado",
                    PorcentajeUsoCPU = metricas.UsoCpuPorcentaje,
                    RAMTotalMB = metricas.RAMTotalMB,
                    RAMDisponibleMB = metricas.RAMDisponibleMB,
                    AlmacenamientoAsignadoMB =
                        metricas.AlmacenamientoAsignadoMB,
                    AlmacenamientoDisponibleMB =
                        metricas.AlmacenamientoDisponibleMB
                };

                decimal healthScore =
                    _healthScoreService.Calcular(servidor);

                // Crear registro histórico.
                var historial = new HistorialMonitoreo
                {
                    IdInstancia = instancia.IdInstancia,
                    Estado = "Conectado",
                    FechaChequeo = metricas.FechaMedicion,
                    HealthScore = healthScore,
                    UsoCpuPorcentaje = metricas.UsoCpuPorcentaje,
                    MemoriaSqlMB = metricas.MemoriaSqlMB,
                    LatenciaLecturaMs = metricas.LatenciaLecturaMs,
                    LatenciaEscrituraMs = metricas.LatenciaEscrituraMs,
                    RAMTotalMB = metricas.RAMTotalMB,
RAMDisponibleMB = metricas.RAMDisponibleMB,
AlmacenamientoAsignadoMB = metricas.AlmacenamientoAsignadoMB,
AlmacenamientoDisponibleMB = metricas.AlmacenamientoDisponibleMB,
                };

                _context.HistorialMonitoreo.Add(historial);

                await _context.SaveChangesAsync();

                TempData["Mensaje"] =
                    $"Métricas de {instancia.Alias} registradas correctamente. " +
                    $"Health Score: {healthScore:N0}/100.";
            }
            catch (Exception ex)
            {
                TempData["Error"] =
                    $"No se pudieron registrar las métricas: {ex.Message}";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
