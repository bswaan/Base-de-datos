using System.Security.Claims;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.ViewComponents
{
    public class NotificacionesViewComponent : ViewComponent
    {
        private readonly MAJDBContext _context;

        public NotificacionesViewComponent(MAJDBContext context) => _context = context;

        public async Task<IViewComponentResult> InvokeAsync()
        {
            int.TryParse(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier), out int id);
            int total = await _context.Notificaciones.CountAsync(n => n.IdUsuario == id && !n.Leida);

            return new HtmlContentViewComponentResult(new HtmlString(
                $"<a href=\"/Errores\" title=\"Notificaciones no leídas\">&#128276; {total}</a>"));
        }
    }
}
