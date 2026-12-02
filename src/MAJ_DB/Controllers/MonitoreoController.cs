
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class MonitoreoController : Controller
    {
        private readonly MAJDBContext _context;

        public MonitoreoController(MAJDBContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var historial = await _context.HistorialMonitoreo
                .AsNoTracking()
                .Include(h => h.InstanciaServidor)
                .OrderByDescending(h => h.FechaChequeo)
                .Take(100)
                .ToListAsync();

            ViewBag.TotalRegistros = historial.Count;

            ViewBag.Conectados = historial.Count(
                h => h.Estado == "Conectado");

            ViewBag.Desconectados = historial.Count(
                h => h.Estado == "Desconectado");

            return View(historial);
        }
    }
}
