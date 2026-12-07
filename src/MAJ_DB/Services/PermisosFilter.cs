
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Services
{
    // Para modificar información de una instancia se necesita
    // el permiso PuedeAdministrar.
    public class PermisosFilter : IAsyncActionFilter
    {
        private readonly MAJDBContext _context;

        public PermisosFilter(MAJDBContext context)
        {
            _context = context;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext context,
            ActionExecutionDelegate next)
        {
            var http = context.HttpContext;

            string controlador =
                context.RouteData.Values["controller"]?.ToString() ?? "";

            // Controladores cuyas operaciones POST requieren
            // autorización sobre una instancia.
            string[] protegidos =
            {
                "BasesDatos",
                "Respaldos",
                "Servidores",
                "Monitoreo"
            };

            // Los demás controladores y las peticiones que no sean POST
            // continúan con su flujo normal.
            if (!HttpMethods.IsPost(http.Request.Method) ||
                !protegidos.Contains(controlador,
                    StringComparer.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            // No permitir operaciones protegidas sin autenticación.
            if (http.User.Identity?.IsAuthenticated != true)
            {
                context.Result = new UnauthorizedResult();
                return;
            }

            // El administrador autenticado puede administrar todas
            // las instancias.
            if (http.User.IsInRole("Administrador"))
            {
                await next();
                return;
            }

            // Obtener el identificador del usuario autenticado.
            string? identificadorUsuario =
                http.User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(identificadorUsuario, out int usuario) ||
                usuario <= 0)
            {
                context.Result = new ForbidResult();
                return;
            }

            int? instancia = null;

            // LIMPIEZA:
            // La instancia se obtiene directamente del registro de
            // la operación. No se confía en el ID enviado por el formulario.
            int? idOperacion = ObtenerArgumentoEntero(
                context,
                "idOperacion");

            if (idOperacion.HasValue)
            {
                instancia = await _context.OperacionesRespaldo
                    .Where(o => o.IdOperacion == idOperacion.Value)
                    .Select(o => (int?)o.IdInstancia)
                    .FirstOrDefaultAsync();
            }
            else
            {
                // Buscar primero el identificador explícito de instancia.
                instancia = ObtenerArgumentoEntero(
                    context,
                    "idInstancia");

                // Si el controlador recibe un ViewModel, buscar
                // su propiedad IdInstancia.
                if (!instancia.HasValue)
                {
                    instancia = ObtenerPropiedadIdInstancia(context);
                }

                // Compatibilidad con acciones que reciben un parámetro
                // llamado "id", excepto las acciones de Respaldos.
                if (!instancia.HasValue &&
                    !controlador.Equals(
                        "Respaldos",
                        StringComparison.OrdinalIgnoreCase))
                {
                    instancia = ObtenerArgumentoEntero(context, "id");
                }
            }

            // Si no se puede determinar la instancia, se deniega
            // la operación por seguridad.
            if (!instancia.HasValue || instancia.Value <= 0)
            {
                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                    ContentType = "text/plain; charset=utf-8",
                    Content = "No fue posible identificar la instancia para validar tus permisos."
                };

                return;
            }

            // Verificar que el usuario tenga permiso de administración
            // y que dicho permiso no haya expirado.
            var ahora = DateTime.UtcNow;

            bool permitido = await _context.PermisosInstancia
                .AnyAsync(p =>
                    p.IdUsuario == usuario &&
                    p.IdInstancia == instancia.Value &&
                    p.PuedeAdministrar &&
                    (p.FechaExpiracion == null ||
                     p.FechaExpiracion > ahora));

            if (!permitido)
            {
                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                    ContentType = "text/plain; charset=utf-8",
                    Content = "No tienes permiso para administrar esta instancia."
                };

                return;
            }

            // La operación está autorizada.
            await next();
        }

        // Busca un argumento entero por nombre, sin distinguir
        // mayúsculas y minúsculas.
        private static int? ObtenerArgumentoEntero(
            ActionExecutingContext context,
            string nombre)
        {
            foreach (var argumento in context.ActionArguments)
            {
                if (argumento.Key.Equals(
                    nombre,
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (argumento.Value is int valor)
                    {
                        return valor;
                    }

                    if (int.TryParse(
                        argumento.Value?.ToString(),
                        out int resultado))
                    {
                        return resultado;
                    }
                }
            }

            // También revisar los valores de la ruta.
            foreach (var valorRuta in context.RouteData.Values)
            {
                if (valorRuta.Key.Equals(
                    nombre,
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(
                        valorRuta.Value?.ToString(),
                        out int resultado))
                    {
                        return resultado;
                    }
                }
            }

            return null;
        }

        // Busca IdInstancia dentro de los modelos recibidos
        // por las acciones del controlador.
        private static int? ObtenerPropiedadIdInstancia(
            ActionExecutingContext context)
        {
            foreach (var argumento in context.ActionArguments.Values)
            {
                if (argumento == null)
                    continue;

                var propiedad = argumento.GetType().GetProperty(
                    "IdInstancia");

                if (propiedad == null)
                    continue;

                var valor = propiedad.GetValue(argumento);

                if (valor is int id && id > 0)
                {
                    return id;
                }

                if (int.TryParse(valor?.ToString(), out int resultado) &&
                    resultado > 0)
                {
                    return resultado;
                }
            }

            return null;
        }
    }
}
