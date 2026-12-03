using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Services
{
    // Para modificar algo en una instancia se necesita el permiso "Administrar".
    public class PermisosFilter : IAsyncActionFilter
    {
        private readonly MAJDBContext _context;

        public PermisosFilter(MAJDBContext context) => _context = context;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var http = context.HttpContext;
            string controlador = context.RouteData.Values["controller"]?.ToString() ?? "";
            string[] protegidos = { "BasesDatos", "Respaldos", "Servidores", "Monitoreo" };

            if (!HttpMethods.IsPost(http.Request.Method) || !protegidos.Contains(controlador) ||
                http.User.Identity?.IsAuthenticated != true || http.User.IsInRole("Administrador"))
            {
                await next();
                return;
            }

            int? instancia = null;
            foreach (var (nombre, valor) in context.ActionArguments)
            {
                if (valor is int n && (nombre == "idInstancia" || (nombre == "id" && controlador != "Respaldos")))
                    instancia = n;
                else if (valor?.GetType().GetProperty("IdInstancia")?.GetValue(valor) is int m)
                    instancia = m;
            }

            // Al limpiar un respaldo manda la instancia de la operación, no la del formulario.
            if (context.ActionArguments.TryGetValue("idOperacion", out var op) && op is int idOperacion)
                instancia = await _context.OperacionesRespaldo
                    .Where(o => o.IdOperacion == idOperacion)
                    .Select(o => (int?)o.IdInstancia)
                    .FirstOrDefaultAsync();

            int.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out int usuario);
            var ahora = DateTime.UtcNow;

            bool permitido = instancia != null && await _context.PermisosInstancia.AnyAsync(p =>
                p.IdUsuario == usuario && p.IdInstancia == instancia && p.PuedeAdministrar &&
                (p.FechaExpiracion == null || p.FechaExpiracion > ahora));

            if (!permitido)
            {
                context.Result = new ContentResult
                {
                    StatusCode = 403,
                    ContentType = "text/plain; charset=utf-8",
                    Content = "No tienes permiso para realizar esta acción en la instancia."
                };
                return;
            }

            await next();
        }
    }
}
