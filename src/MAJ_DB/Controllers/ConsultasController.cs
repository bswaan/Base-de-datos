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
            var viewModel = new ConsultasOptimizadasViewModel
            {
                Busqueda = busqueda?.Trim(),
                BaseSeleccionada = baseSeleccionada?.Trim()
            };

            try
            {
                viewModel.BasesDisponibles = await _optimizacionService.ObtenerBasesDeDatosAsync();
            }
            catch (SqlException)
            {
                TempData["Error"] = "No fue posible obtener la lista de bases de datos del servidor SQL Server.";
            }

            // Si no hay base seleccionada ni texto de búsqueda (ej. al entrar o presionar Limpiar),
            // se devuelve la tabla vacía sin mostrar registros previos.
            if (string.IsNullOrWhiteSpace(viewModel.BaseSeleccionada) &&
                string.IsNullOrWhiteSpace(viewModel.Busqueda))
            {
                return View(viewModel);
            }

            var query = _context.ConsultasOptimizadas.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(viewModel.BaseSeleccionada))
            {
                query = query.Where(c => c.BaseDatos == viewModel.BaseSeleccionada);
            }

            if (!string.IsNullOrWhiteSpace(viewModel.Busqueda))
            {
                query = query.Where(c =>
                    c.NombreObjeto.Contains(viewModel.Busqueda) ||
                    c.BaseDatos.Contains(viewModel.Busqueda) ||
                    c.HallazgoHeuristico.Contains(viewModel.Busqueda));
            }

            var registros = await query
                .OrderByDescending(c => c.FechaAnalisis)
                .ThenByDescending(c => c.PorcentajeMejoraEstimada)
                .ToListAsync();

            viewModel.Resultados = registros.Select(c => new ConsultaResultadoItemViewModel
            {
                Id = c.Id,
                NombreObjeto = c.NombreObjeto,
                BaseDatos = c.BaseDatos,
                TipoObjeto = c.TipoObjeto,
                PorcentajeMejoraEstimada = c.PorcentajeMejoraEstimada,
                TieneHallazgos = c.PorcentajeMejoraEstimada > 0,
                EtiquetaMejora = c.PorcentajeMejoraEstimada > 0
                    ? $"+{c.PorcentajeMejoraEstimada:0}% (Estimado)"
                    : "No disponible",
                TipoMetrica = c.TipoMetrica,
                HallazgoHeuristico = c.HallazgoHeuristico,
                ConsultaOriginal = c.ConsultaOriginal,
                SugerenciaOptimizacion = c.SugerenciaOptimizacion,
                FechaAnalisis = c.FechaAnalisis
            }).ToList();

            return View(viewModel);
        }

        // POST: /Consultas/Analizar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Analizar(string? baseDatos)
        {
            if (string.IsNullOrWhiteSpace(baseDatos))
            {
                TempData["Error"] = "Entrada inválida: debes seleccionar una base de datos antes de iniciar el análisis.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var (totalAnalizados, conHallazgos) = await _optimizacionService.EjecutarAnalisisAsync(baseDatos);

                if (totalAnalizados == 0)
                {
                    TempData["Mensaje"] = $"Análisis completado sobre '{baseDatos}': la base de datos no contiene procedimientos ni tablas de usuario.";
                }
                else if (conHallazgos > 0)
                {
                    TempData["Mensaje"] = $"Análisis completado sobre '{baseDatos}': {totalAnalizados} objetos revisados ({conHallazgos} con oportunidades de mejora estimadas).";
                }
                else
                {
                    TempData["Mensaje"] = $"Análisis completado sobre '{baseDatos}': {totalAnalizados} objetos revisados sin hallazgos críticos.";
                }
            }
            catch (ArgumentException ex)
            {
                TempData["Error"] = ex.Message;
            }
            catch (KeyNotFoundException ex)
            {
                TempData["Error"] = ex.Message;
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Number switch
                {
                    4060 => $"Acceso denegado: no es posible abrir la base de datos '{baseDatos}'.",
                    229 or 262 => $"Permisos insuficientes en SQL Server para inspeccionar metadatos en '{baseDatos}'.",
                    -2 => $"Tiempo de espera agotado al conectar con '{baseDatos}'.",
                    _ => $"No se pudo completar el análisis en '{baseDatos}' debido a un error de acceso al motor SQL."
                };
            }
            catch (Exception)
            {
                TempData["Error"] = "Ocurrió un error inesperado al procesar el análisis de consultas.";
            }

            return RedirectToAction(nameof(Index), new { baseSeleccionada = baseDatos });
        }
    }
}