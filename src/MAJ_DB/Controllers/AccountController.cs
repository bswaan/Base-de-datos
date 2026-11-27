using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MAJ_DB.Controllers
{
    public class AccountController : Controller
    {
        private readonly MAJDBContext _context;

        public AccountController(MAJDBContext context)
        {
            _context = context;
        }

        public IActionResult Login()
        {
            return View();
        }

        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Comprobar si el correo ya está registrado
            bool correoExiste = await _context.Usuarios
                .AnyAsync(u => u.Correo == model.Correo);

            if (correoExiste)
            {
                ModelState.AddModelError(
                    "Correo",
                    "Este correo ya se encuentra registrado.");

                return View(model);
            }

            // Crear el usuario
            var usuario = new Usuario
            {
                Nombre = model.Nombre,
                Correo = model.Correo,
                FechaRegistro = DateTime.Now,
                Activo = true
            };

            // Proteger la contraseña mediante hashing
            var hasher = new PasswordHasher<Usuario>();

            usuario.PasswordHash = hasher.HashPassword(
                usuario,
                model.Password);

            // Guardar en SQL Server
            _context.Usuarios.Add(usuario);

            await _context.SaveChangesAsync();

            ViewBag.Mensaje = "¡Tu cuenta se creó correctamente!";

            ModelState.Clear();

            return View(new RegisterViewModel());
        }

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Login(LoginViewModel model)
{
    if (!ModelState.IsValid)
    {
        return View(model);
    }

    var usuario = await _context.Usuarios
        .FirstOrDefaultAsync(u => u.Correo == model.Correo);

    if (usuario == null || !usuario.Activo)
    {
        ModelState.AddModelError(
            "",
            "Correo o contraseña incorrectos.");

        return View(model);
    }

    var hasher = new PasswordHasher<Usuario>();

    var resultado = hasher.VerifyHashedPassword(
        usuario,
        usuario.PasswordHash,
        model.Password);

    if (resultado == PasswordVerificationResult.Failed)
    {
        ModelState.AddModelError(
            "",
            "Correo o contraseña incorrectos.");

        return View(model);
    }

    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, usuario.IdUsuario.ToString()),
        new Claim(ClaimTypes.Name, usuario.Nombre),
        new Claim(ClaimTypes.Email, usuario.Correo)
    };

    var identidad = new ClaimsIdentity(
        claims,
        CookieAuthenticationDefaults.AuthenticationScheme);

    var principal = new ClaimsPrincipal(identidad);

    await HttpContext.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
            IsPersistent = model.Recordarme
        });

    return RedirectToAction("Index", "Home");
}
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Logout()
{
    await HttpContext.SignOutAsync(
        CookieAuthenticationDefaults.AuthenticationScheme);

    return RedirectToAction("Login", "Account");
}

    }
}
