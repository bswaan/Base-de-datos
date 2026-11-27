
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly MAJDBContext _context;

    public HomeController(MAJDBContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var conexion = _context.Database.GetDbConnection();

        ViewBag.NombreServidor = conexion.DataSource;
        ViewBag.NombreBaseDatos = conexion.Database;

        bool conectado = await _context.Database.CanConnectAsync();

        ViewBag.EstadoConexion = conectado
            ? "Conectado"
            : "Desconectado";

        ViewBag.VersionSQL = conectado
            ? conexion.ServerVersion
            : "No disponible";

        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
