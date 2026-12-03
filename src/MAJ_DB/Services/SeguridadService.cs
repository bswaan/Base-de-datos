using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Services
{
    public static class SesionUsuario
    {
        // En cada petición: expulsa usuarios deshabilitados y carga sus roles vigentes.
        public static async Task Validar(CookieValidatePrincipalContext ctx)
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<MAJDBContext>();
            int.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out int id);

            if (!await db.Usuarios.AnyAsync(u => u.IdUsuario == id && u.Activo))
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var ahora = DateTime.UtcNow;
            var roles = await (from ur in db.UsuarioRoles
                               join r in db.Roles on ur.IdRol equals r.IdRol
                               where ur.IdUsuario == id &&
                                     (ur.FechaExpiracion == null || ur.FechaExpiracion > ahora)
                               select r.Nombre).ToListAsync();

            var claims = ctx.Principal!.Claims.Where(c => c.Type != ClaimTypes.Role).ToList();
            claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

            ctx.ReplacePrincipal(new ClaimsPrincipal(
                new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        }
    }

    // Registra en la bitácora los inicios de sesión y las acciones enviadas por formulario.
    public class BitacoraFilter : IAsyncActionFilter
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<BitacoraFilter> _logger;

        public BitacoraFilter(IServiceScopeFactory scopes, ILogger<BitacoraFilter> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var http = context.HttpContext;
            bool autenticado = http.User.Identity?.IsAuthenticated == true;
            string? correo = http.User.FindFirstValue(ClaimTypes.Email);
            string? idTexto = http.User.FindFirstValue(ClaimTypes.NameIdentifier);

            var ejecutado = await next();

            if (!HttpMethods.IsPost(http.Request.Method)) return;

            string accion = $"{context.RouteData.Values["controller"]}/{context.RouteData.Values["action"]}";

            if (accion == "Account/Login" && ejecutado.Result is RedirectToActionResult &&
                context.ActionArguments.Values.OfType<LoginViewModel>().FirstOrDefault() is { } login)
            {
                correo = login.Correo;
                idTexto = null;
            }
            else if (!autenticado)
            {
                return;
            }

            // Solo identificadores; nunca contraseñas ni el contenido del formulario.
            var ids = context.ActionArguments
                .Where(a => a.Key.StartsWith("id", StringComparison.OrdinalIgnoreCase) && a.Value is int)
                .Select(a => $"{a.Key}={a.Value}");

            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MAJDBContext>();
                db.BitacoraActividad.Add(new Actividad
                {
                    IdUsuario = int.TryParse(idTexto, out int id) ? id : null,
                    Usuario = correo ?? "desconocido",
                    Accion = accion,
                    Detalle = string.Join(", ", ids) +
                              (ejecutado.Exception != null ? " (terminó con error)" : "")
                });
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo guardar la bitácora.");
            }
        }
    }
}
