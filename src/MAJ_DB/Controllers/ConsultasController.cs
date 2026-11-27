using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class ConsultasController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly OptimizacionService _optimizacionService;

        public ConsultasController(MAJDBContext context, OptimizacionService optimizacionService)
        {
            _context = context;
            _optimizacionService = optimizacionService;
        }

        // GET: /Consultas
        public async Task<IActionResult> Index(string? busqueda, string? baseSeleccionada)
        {
            var basesDisponibles = await _optimizacionService.ObtenerBasesDeDatosAsync();
            ViewBag.BasesDisponibles = basesDisponibles;
            ViewBag.Busqueda = busqueda;
            ViewBag.BaseSeleccionada = baseSeleccionada;

            var query = _context.ConsultasOptimizadas.AsQueryable();

            if (!string.IsNullOrWhiteSpace(baseSeleccionada))
            {
                query = query.Where(c => c.BaseDatos == baseSeleccionada);
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                query = query.Where(c =>
                    c.NombreObjeto.Contains(busqueda) ||
                    c.BaseDatos.Contains(busqueda) ||
                    c.HallazgoHeuristico.Contains(busqueda));
            }

            var resultados = await query
                .OrderByDescending(c => c.FechaAnalisis)
                .ThenByDescending(c => c.PorcentajeMejoraEstimada)
                .ToListAsync();

            return View(resultados);
        }

        // POST: /Consultas/Analizar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Analizar(string baseDatos)
        {
            if (string.IsNullOrWhiteSpace(baseDatos))
            {
                TempData["Error"] = "Selecciona una base de datos válida para analizar.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                int detectados = await _optimizacionService.EjecutarAnalisisAsync(baseDatos);
                TempData["Mensaje"] = detectados > 0
                    ? $"Análisis completado sobre '{baseDatos}': se encontraron {detectados} oportunidades de optimización."
                    : $"Análisis completado sobre '{baseDatos}': no se detectaron problemas heurísticos.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Error al analizar '{baseDatos}': {ex.Message}";
            }

            return RedirectToAction(nameof(Index), new { baseSeleccionada = baseDatos });
        }
    }
}