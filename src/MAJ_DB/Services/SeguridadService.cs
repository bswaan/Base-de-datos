
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Services
{
    public static class SesionUsuario
    {
        // En cada petición:
        // 1. Verifica que el usuario siga activo.
        // 2. Actualiza sus roles vigentes.
        // 3. Invalida sesiones de usuarios deshabilitados.

        public static async Task Validar(CookieValidatePrincipalContext ctx)
        {
            var db = ctx.HttpContext.RequestServices
                .GetRequiredService<MAJDBContext>();

            int.TryParse(
                ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier),
                out int id);

            // Si el usuario no existe o está deshabilitado,
            // se invalida su sesión.
            bool usuarioActivo = await db.Usuarios.AnyAsync(u =>
                u.IdUsuario == id && u.Activo);

            if (!usuarioActivo)
            {
                ctx.RejectPrincipal();

                await ctx.HttpContext.SignOutAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme);

                return;
            }

            // Consultar únicamente los roles vigentes.
            var ahora = DateTime.UtcNow;

            var roles = await (
                from ur in db.UsuarioRoles
                join r in db.Roles on ur.IdRol equals r.IdRol
                where ur.IdUsuario == id &&
                      (ur.FechaExpiracion == null ||
                       ur.FechaExpiracion > ahora)
                select r.Nombre
            ).ToListAsync();

            // Eliminar los roles anteriores para evitar
            // conservar permisos que ya fueron revocados.
            var claims = ctx.Principal!.Claims
                .Where(c => c.Type != ClaimTypes.Role)
                .ToList();

            claims.AddRange(
                roles.Select(r =>
                    new Claim(ClaimTypes.Role, r)));

            // Actualizar la identidad de la sesión.
            var identidad = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            ctx.ReplacePrincipal(new ClaimsPrincipal(identidad));
        }
    }

    // Registra inicios de sesión y operaciones POST.
    // Nunca almacena contraseñas ni contenido sensible de formularios.

    public class BitacoraFilter : IAsyncActionFilter
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<BitacoraFilter> _logger;

        public BitacoraFilter(
            IServiceScopeFactory scopes,
            ILogger<BitacoraFilter> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext context,
            ActionExecutionDelegate next)
        {
            var http = context.HttpContext;

            // Solo registrar operaciones POST.
            if (!HttpMethods.IsPost(http.Request.Method))
            {
                await next();
                return;
            }

            bool autenticado =
                http.User.Identity?.IsAuthenticated == true;

            string accion =
                $"{context.RouteData.Values["controller"]}/" +
                $"{context.RouteData.Values["action"]}";

            bool esLogin = accion.Equals(
                "Account/Login",
                StringComparison.OrdinalIgnoreCase);

            string? correo =
                http.User.FindFirstValue(ClaimTypes.Email);

            string? idTexto =
                http.User.FindFirstValue(ClaimTypes.NameIdentifier);

            // Ejecutar primero la acción solicitada.
            var ejecutado = await next();

            // Permitir registrar intentos de inicio de sesión
            // incluso cuando el usuario todavía no está autenticado.
            LoginViewModel? login = esLogin
                ? context.ActionArguments.Values
                    .OfType<LoginViewModel>()
                    .FirstOrDefault()
                : null;

            if (esLogin && login != null)
            {
                correo = login.Correo;
                idTexto = null;
            }
            else if (!autenticado)
            {
                // No registrar formularios anónimos de otros controladores.
                return;
            }

            // Registrar únicamente identificadores numéricos.
            // Nunca recorrer ni guardar todos los campos del formulario.
            var ids = context.ActionArguments
                .Where(a =>
                    a.Key.StartsWith(
                        "id",
                        StringComparison.OrdinalIgnoreCase) &&
                    a.Value is int)
                .Select(a => $"{a.Key}={a.Value}")
                .ToList();

            string detalle = string.Join(", ", ids);

            // Diferenciar el resultado del inicio de sesión.
            if (esLogin)
            {
                bool loginExitoso =
                    ejecutado.Exception == null &&
                    ejecutado.Result is RedirectToActionResult;

                detalle = loginExitoso
                    ? "Inicio de sesión exitoso."
                    : "Intento de inicio de sesión fallido.";
            }
            else if (ejecutado.Exception != null)
            {
                detalle = string.IsNullOrWhiteSpace(detalle)
                    ? "La operación terminó con error."
                    : detalle + " (terminó con error)";
            }

            try
            {
                // Crear un ámbito independiente para guardar la bitácora.
                using var scope = _scopes.CreateScope();

                var db = scope.ServiceProvider
                    .GetRequiredService<MAJDBContext>();

                db.BitacoraActividad.Add(new Actividad
                {
                    IdUsuario = int.TryParse(
                        idTexto,
                        out int id)
                            ? id
                            : null,

                    Usuario = string.IsNullOrWhiteSpace(correo)
                        ? "desconocido"
                        : correo,

                    Accion = accion,

                    Detalle = detalle
                });

                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // Un error de auditoría no debe interrumpir
                // la operación principal.
                _logger.LogError(
                    ex,
                    "No se pudo guardar la bitácora de la acción {Accion}.",
                    accion);
            }
        }
    }
}
