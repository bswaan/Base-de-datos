
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Controllers
{
    public class PruebaConexionController : Controller
    {
        private readonly MAJDBContext _context;

        public PruebaConexionController(MAJDBContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            bool conectado = await _context.Database.CanConnectAsync();

            if (conectado)
            {
                return Content("¡Conexión exitosa con SQL Server y la base de datos MAJ_DB!");
            }

            return Content("No se pudo conectar con SQL Server.");
        }
    }
}
