using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.ViewModels;

namespace MAJ_DB.Controllers
{
[Authorize]
public class UsuariosController : Controller    {
        private readonly MAJDBContext _context;

        public UsuariosController(MAJDBContext context) => _context = context;

        private bool EsPropio(int id) =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString();
[Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Index()
        {
            var usuarios = await _context.Usuarios.AsNoTracking().OrderBy(u => u.Nombre).ToListAsync();
            var roles = await _context.Roles.AsNoTracking().ToListAsync();
            var asignados = await _context.UsuarioRoles.AsNoTracking().ToListAsync();

            var filas = usuarios.Select(u =>
            {
                var a = asignados.FirstOrDefault(x => x.IdUsuario == u.IdUsuario);
                return new UsuarioFila
                {
                    Usuario = u,
                    Rol = roles.FirstOrDefault(r => r.IdRol == a?.IdRol)?.Nombre,
                    Expira = a?.FechaExpiracion
                };
            }).ToList();

            return View(filas);
        }

   [Authorize(Roles = "Administrador")]
[HttpGet]
        public async Task<IActionResult> Formulario(int id = 0)
        {
            var modelo = new UsuarioFormViewModel();

            if (id != 0)
            {
                var u = await _context.Usuarios.FindAsync(id);
                if (u == null) return NotFound();

                var rol = await _context.UsuarioRoles.FirstOrDefaultAsync(x => x.IdUsuario == id);
                var permisos = await _context.PermisosInstancia.Where(p => p.IdUsuario == id).ToListAsync();

                modelo = new UsuarioFormViewModel
                {
                    IdUsuario = id,
                    Nombre = u.Nombre,
                    Correo = u.Correo,
                    IdRol = rol?.IdRol ?? 0,
                    FechaExpiracion = rol?.FechaExpiracion?.ToLocalTime().Date,
                    Ver = permisos.Where(p => p.PuedeVer).Select(p => p.IdInstancia).ToList(),
                    Administrar = permisos.Where(p => p.PuedeAdministrar).Select(p => p.IdInstancia).ToList()
                };
            }

            await CargarListas();
            return View(modelo);
        }

     [Authorize(Roles = "Administrador")]
[HttpPost]
[ValidateAntiForgeryToken]
        public async Task<IActionResult> Formulario(UsuarioFormViewModel modelo)
        {
            bool nuevo = modelo.IdUsuario == 0;

            if (nuevo && string.IsNullOrEmpty(modelo.Password))
                ModelState.AddModelError(nameof(modelo.Password), "Escribe una contraseña.");

            if (await _context.Usuarios.AnyAsync(u => u.Correo == modelo.Correo && u.IdUsuario != modelo.IdUsuario))
                ModelState.AddModelError(nameof(modelo.Correo), "Este correo ya está registrado.");

            if (!ModelState.IsValid)
            {
                await CargarListas();
                return View(modelo);
            }

            var usuario = nuevo
                ? new Usuario { FechaRegistro = DateTime.Now, Activo = true }
                : await _context.Usuarios.FindAsync(modelo.IdUsuario);
            if (usuario == null) return NotFound();

            usuario.Nombre = modelo.Nombre;
            usuario.Correo = modelo.Correo;

            if (!string.IsNullOrEmpty(modelo.Password))
            {
                usuario.PasswordHash = new PasswordHasher<Usuario>().HashPassword(usuario, modelo.Password);
                usuario.TokenRecuperacion = null;
                usuario.TokenExpiracion = null;
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();

            if (nuevo) _context.Usuarios.Add(usuario);
            await _context.SaveChangesAsync();

            // Nadie puede quitarse a sí mismo el rol de administrador.
            if (!EsPropio(usuario.IdUsuario))
            {
                _context.UsuarioRoles.RemoveRange(
                    _context.UsuarioRoles.Where(x => x.IdUsuario == usuario.IdUsuario));
                _context.PermisosInstancia.RemoveRange(
                    _context.PermisosInstancia.Where(x => x.IdUsuario == usuario.IdUsuario));
                await _context.SaveChangesAsync();

                // El rol es válido hasta el final del día elegido.
                DateTime? expira = modelo.FechaExpiracion?.Date.AddDays(1).ToUniversalTime();

                if (modelo.IdRol != 0)
                    _context.UsuarioRoles.Add(new UsuarioRol
                    {
                        IdUsuario = usuario.IdUsuario,
                        IdRol = modelo.IdRol,
                        FechaExpiracion = expira
                    });

                foreach (int idInstancia in modelo.Ver.Union(modelo.Administrar))
                    _context.PermisosInstancia.Add(new PermisoInstancia
                    {
                        IdUsuario = usuario.IdUsuario,
                        IdInstancia = idInstancia,
                        PuedeVer = true,
                        PuedeAdministrar = modelo.Administrar.Contains(idInstancia),
                        FechaExpiracion = expira
                    });

                await _context.SaveChangesAsync();
            }

            await transaccion.CommitAsync();

            TempData["Mensaje"] = "Usuario guardado.";
            return RedirectToAction(nameof(Index));
        }

     [Authorize(Roles = "Administrador")]
[HttpPost]
[ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarEstado(int id)
        {
            var usuario = await _context.Usuarios.FindAsync(id);
            if (usuario == null) return NotFound();

            if (EsPropio(id))
                TempData["Mensaje"] = "No puedes deshabilitar tu propia cuenta.";
            else
            {
                usuario.Activo = !usuario.Activo;
                await _context.SaveChangesAsync();
                TempData["Mensaje"] = "Estado actualizado.";
            }

            return RedirectToAction(nameof(Index));
        }
[Authorize(Roles = "Administrador")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            var usuario = await _context.Usuarios.FindAsync(id);
            if (usuario == null) return NotFound();

            if (EsPropio(id))
                TempData["Mensaje"] = "No puedes eliminar tu propia cuenta.";
            else
            {
                _context.Usuarios.Remove(usuario);
                await _context.SaveChangesAsync();
                TempData["Mensaje"] = "Usuario eliminado.";
            }

            return RedirectToAction(nameof(Index));
        }

[HttpGet]
        public async Task<IActionResult> Bitacora(string? busqueda)
        {
            var consulta = _context.BitacoraActividad.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(busqueda))
                consulta = consulta.Where(a => a.Usuario.Contains(busqueda) || a.Accion.Contains(busqueda));

            ViewBag.Busqueda = busqueda;
            return View(await consulta.OrderByDescending(a => a.Fecha).Take(200).ToListAsync());
        }

        private async Task CargarListas()
        {
            ViewBag.Roles = await _context.Roles.AsNoTracking().OrderBy(r => r.Nombre).ToListAsync();
            ViewBag.Instancias = await _context.InstanciasServidor.AsNoTracking().OrderBy(i => i.Alias).ToListAsync();
        }
    }
}
