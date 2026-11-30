
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;

namespace MAJ_DB.Controllers
{
    public class AccountController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly EmailService _emailService;

        public AccountController(
            MAJDBContext context,
            EmailService emailService)
        {
            _context = context;
            _emailService = emailService;
        }

        // INICIAR SESIÓN
        public IActionResult Login()
        {
            return View();
        }

        // REGISTRO
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            bool correoExiste = await _context.Usuarios
                .AnyAsync(u => u.Correo == model.Correo);

            if (correoExiste)
            {
                ModelState.AddModelError(
                    "Correo",
                    "Este correo ya se encuentra registrado.");

                return View(model);
            }

            var usuario = new Usuario
            {
                Nombre = model.Nombre,
                Correo = model.Correo,
                FechaRegistro = DateTime.Now,
                Activo = true
            };

            var hasher = new PasswordHasher<Usuario>();

            usuario.PasswordHash = hasher.HashPassword(
                usuario,
                model.Password);

            _context.Usuarios.Add(usuario);
            await _context.SaveChangesAsync();

            ViewBag.Mensaje = "¡Tu cuenta se creó correctamente!";
            ModelState.Clear();

            return View(new RegisterViewModel());
        }

        // LOGIN
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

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
                new Claim(
                    ClaimTypes.NameIdentifier,
                    usuario.IdUsuario.ToString()),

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

        // CERRAR SESIÓN
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);

            return RedirectToAction("Login", "Account");
        }

        // MOSTRAR FORMULARIO DE RECUPERACIÓN
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        // SOLICITAR RECUPERACIÓN
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string correo)
        {
            if (string.IsNullOrWhiteSpace(correo))
            {
                ViewBag.Error = "Ingresa tu correo electrónico.";
                return View();
            }

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u =>
                    u.Correo == correo && u.Activo);

            if (usuario == null)
            {
                ViewBag.Mensaje =
                    "Si el correo está registrado, recibirás un enlace de recuperación.";
                return View();
            }

            // Generar token aleatorio de 32 bytes.
            string token = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(32));

            // Guardar únicamente el hash del token.
            string tokenHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(token)));

            usuario.TokenRecuperacion = tokenHash;
            usuario.TokenExpiracion = DateTime.UtcNow.AddMinutes(30);

            await _context.SaveChangesAsync();

            // Crear enlace de recuperación.
            string enlace = Url.Action(
                nameof(ResetPassword),
                "Account",
                new { token = token, correo = usuario.Correo },
                Request.Scheme)!;

            string mensaje = $@"
                <h2>Recuperación de contraseña - MAJ_DB</h2>
                <p>Hemos recibido una solicitud para restablecer tu contraseña.</p>
                <p>Haz clic en el siguiente enlace:</p>
                <a href='{enlace}'>Restablecer mi contraseña</a>
                <p>Este enlace vence en 30 minutos.</p>
                <p>Si no solicitaste este cambio, ignora este correo.</p>";

            try
            {
                await _emailService.EnviarCorreoAsync(
                    usuario.Correo,
                    "Recuperación de contraseña - MAJ_DB",
                    mensaje);

                ViewBag.Mensaje =
                    "Si el correo está registrado, recibirás un enlace de recuperación.";
            }
            catch
            {
                usuario.TokenRecuperacion = null;
                usuario.TokenExpiracion = null;

                await _context.SaveChangesAsync();

                ViewBag.Error =
                    "No fue posible enviar el correo. Verifica la configuración e inténtalo nuevamente.";
            }

            return View();
        }

        // MOSTRAR FORMULARIO PARA CAMBIAR CONTRASEÑA
        [HttpGet]
        public async Task<IActionResult> ResetPassword(
            string token,
            string correo)
        {
            if (string.IsNullOrWhiteSpace(token) ||
                string.IsNullOrWhiteSpace(correo))
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            string tokenHash = ObtenerHashToken(token);

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u =>
                    u.Correo == correo &&
                    u.TokenExpiracion > DateTime.UtcNow);

            if (usuario == null ||
                !TokenValido(usuario.TokenRecuperacion, tokenHash))
            {
                TempData["Error"] =
                    "El enlace es inválido o ha expirado.";

                return RedirectToAction(nameof(ForgotPassword));
            }

            ViewBag.Token = token;
            ViewBag.Correo = correo;

            return View();
        }

        // GUARDAR NUEVA CONTRASEÑA
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(
            string token,
            string correo,
            string nuevaPassword,
            string confirmarPassword)
        {
            ViewBag.Token = token;
            ViewBag.Correo = correo;

            if (string.IsNullOrWhiteSpace(nuevaPassword) ||
                nuevaPassword.Length < 8)
            {
                ViewBag.Error =
                    "La contraseña debe tener al menos 8 caracteres.";

                return View();
            }

            if (nuevaPassword != confirmarPassword)
            {
                ViewBag.Error =
                    "Las contraseñas no coinciden.";

                return View();
            }

            string tokenHash = ObtenerHashToken(token);

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u =>
                    u.Correo == correo &&
                    u.Activo &&
                    u.TokenExpiracion > DateTime.UtcNow);

            if (usuario == null ||
                !TokenValido(usuario.TokenRecuperacion, tokenHash))
            {
                ViewBag.Error =
                    "El enlace es inválido o ha expirado. Solicita uno nuevo.";

                return View();
            }

            // Actualizar contraseña mediante hashing.
            var hasher = new PasswordHasher<Usuario>();

            usuario.PasswordHash = hasher.HashPassword(
                usuario,
                nuevaPassword);

            // Invalidar el token después de utilizarlo.
            usuario.TokenRecuperacion = null;
            usuario.TokenExpiracion = null;

            await _context.SaveChangesAsync();

            TempData["Mensaje"] =
                "Tu contraseña se restableció correctamente. Ya puedes iniciar sesión.";

            return RedirectToAction(nameof(Login));
        }

        // GENERAR HASH DEL TOKEN
        private string ObtenerHashToken(string token)
        {
            return Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        }

        // COMPROBAR QUE EL TOKEN COINCIDA
        private bool TokenValido(string? tokenGuardado, string tokenRecibido)
        {
            if (string.IsNullOrEmpty(tokenGuardado))
                return false;

            byte[] guardado = Encoding.UTF8.GetBytes(tokenGuardado);
            byte[] recibido = Encoding.UTF8.GetBytes(tokenRecibido);

            return guardado.Length == recibido.Length &&
                   CryptographicOperations.FixedTimeEquals(
                       guardado,
                       recibido);
        }
    }
}
