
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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.AspNetCore.Authorization;
namespace MAJ_DB.Controllers
{
    public class AccountController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly EmailService _emailService;
        private readonly ILogger<AccountController> _logger;
        private readonly IMemoryCache _memoryCache;
public AccountController(
    MAJDBContext context,
    EmailService emailService,
    ILogger<AccountController> logger,
    IMemoryCache memoryCache)
{
    _context = context;
    _emailService = emailService;
    _logger = logger;
    _memoryCache = memoryCache;
}

        // ==========================================
        // MOSTRAR INICIO DE SESIÓN
        // ==========================================

        [HttpGet]
       [HttpGet]
[HttpGet]
public IActionResult Login()
{
    return View();
}
        // ==========================================
        // MOSTRAR REGISTRO
        // ==========================================

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        // ==========================================
        // REGISTRAR USUARIO
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            string correo = model.Correo.Trim().ToLowerInvariant();

            bool correoExiste = await _context.Usuarios
                .AnyAsync(u => u.Correo == correo);

            if (correoExiste)
            {
                ModelState.AddModelError(
                    "Correo",
                    "Este correo ya se encuentra registrado.");

                return View(model);
            }

            // Los nuevos registros reciben el rol Usuario.
            // Nunca se asigna Administrador automáticamente.
            var rolUsuario = await _context.Roles
                .FirstOrDefaultAsync(r => r.Nombre == "Usuario");

            if (rolUsuario == null)
            {
                _logger.LogError(
                    "No existe el rol Usuario en la base de datos.");

                ModelState.AddModelError(
                    "",
                    "No se puede completar el registro porque la configuración de roles está incompleta.");

                return View(model);
            }

            await using var transaccion =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var usuario = new Usuario
                {
                    Nombre = model.Nombre.Trim(),
                    Correo = correo,
                    FechaRegistro = DateTime.Now,
                    Activo = true
                };

                var hasher = new PasswordHasher<Usuario>();

                usuario.PasswordHash = hasher.HashPassword(
                    usuario,
                    model.Password);

                _context.Usuarios.Add(usuario);

                await _context.SaveChangesAsync();

                // Asignar el rol estándar al nuevo usuario.
                _context.UsuarioRoles.Add(new UsuarioRol
                {
                    IdUsuario = usuario.IdUsuario,
                    IdRol = rolUsuario.IdRol,
                    FechaExpiracion = null
                });

                await _context.SaveChangesAsync();

              await transaccion.CommitAsync();

TempData["Mensaje"] =
    "¡Tu cuenta se creó correctamente! Ya puedes iniciar sesión.";

return RedirectToAction(nameof(Login));
            }
            catch (DbUpdateException ex)
            {
                await transaccion.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Error al registrar el usuario {Correo}.",
                    correo);

                ModelState.AddModelError(
                    "",
                    "No fue posible registrar la cuenta. Verifica los datos e inténtalo nuevamente.");

                return View(model);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // ==========================================
        // INICIAR SESIÓN
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            string correo = model.Correo.Trim().ToLowerInvariant();

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.Correo == correo);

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

            // Actualizar el hash si el algoritmo o sus parámetros
            // necesitan una actualización.
            if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
            {
                usuario.PasswordHash = hasher.HashPassword(
                    usuario,
                    model.Password);

                await _context.SaveChangesAsync();
            }

            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    usuario.IdUsuario.ToString()),

                new Claim(
                    ClaimTypes.Name,
                    usuario.Nombre),

                new Claim(
                    ClaimTypes.Email,
                    usuario.Correo)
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

        // ==========================================
        // CERRAR SESIÓN
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);

return RedirectToAction("Inicio", "Home");        }

        // ==========================================
        // MOSTRAR RECUPERACIÓN DE CONTRASEÑA
        // ==========================================

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        // ==========================================
        // SOLICITAR RECUPERACIÓN
        // ==========================================

     
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> ForgotPassword(string correo)
{
    if (string.IsNullOrWhiteSpace(correo))
    {
        ViewBag.Error = "Ingresa tu correo electrónico.";
        return View();
    }

    correo = correo.Trim().ToLowerInvariant();

    // Crear una clave sin guardar el correo directamente en caché.
    string hashCorreo = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(correo)));

    string claveCooldown = $"RecoveryCooldown_{hashCorreo}";

    // Comprobar si todavía existe un tiempo de espera.
    if (_memoryCache.TryGetValue(
        claveCooldown, out DateTime expiracion))
    {
        int segundosRestantes = Math.Max(
            1,
            (int)Math.Ceiling(
                (expiracion - DateTime.UtcNow).TotalSeconds));

        if (segundosRestantes > 0)
        {
            ViewBag.Error =
                "Debes esperar antes de solicitar otro enlace.";

            ViewBag.CooldownSeconds = segundosRestantes;
            ViewBag.Correo = correo;

            return View();
        }
    }

    // Aplicar espera de 60 segundos.
    DateTime nuevaExpiracion = DateTime.UtcNow.AddSeconds(60);

    _memoryCache.Set(
        claveCooldown,
        nuevaExpiracion,
        nuevaExpiracion);

    var mensajeGenerico =
        "Si el correo está registrado, recibirás un enlace de recuperación.";

    var usuario = await _context.Usuarios
        .FirstOrDefaultAsync(u =>
            u.Correo == correo && u.Activo);

    // No revelar si el correo existe.
    if (usuario == null)
    {
        ViewBag.Mensaje = mensajeGenerico;
        ViewBag.CooldownSeconds = 60;
        ViewBag.Correo = correo;

        return View();
    }

    // Generar token aleatorio de 32 bytes.
    string token = Convert.ToHexString(
        RandomNumberGenerator.GetBytes(32));

    // Guardar únicamente el hash del token.
    string tokenHash = ObtenerHashToken(token);

    usuario.TokenRecuperacion = tokenHash;
    usuario.TokenExpiracion = DateTime.UtcNow.AddMinutes(30);

    await _context.SaveChangesAsync();

    string enlace = Url.Action(
        nameof(ResetPassword),
        "Account",
        new
        {
            token,
            correo = usuario.Correo
        },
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

        ViewBag.Mensaje = mensajeGenerico;
    }
    catch (Exception ex)
    {
        _logger.LogError(
            ex,
            "No se pudo enviar el correo de recuperación.");

        usuario.TokenRecuperacion = null;
        usuario.TokenExpiracion = null;

        await _context.SaveChangesAsync();

        ViewBag.Mensaje = mensajeGenerico;
    }

    ViewBag.CooldownSeconds = 60;
    ViewBag.Correo = correo;

    return View();
}


        // ==========================================
        // MOSTRAR FORMULARIO DE NUEVA CONTRASEÑA
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> ResetPassword(
            string token,
            string correo)
        {
            if (!TokenTieneFormatoValido(token) ||
                string.IsNullOrWhiteSpace(correo))
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            correo = correo.Trim().ToLowerInvariant();

            string tokenHash = ObtenerHashToken(token);

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u =>
                    u.Correo == correo &&
                    u.Activo &&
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

        // ==========================================
        // GUARDAR NUEVA CONTRASEÑA
        // ==========================================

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

            if (!TokenTieneFormatoValido(token) ||
                string.IsNullOrWhiteSpace(correo))
            {
                ViewBag.Error =
                    "El enlace es inválido o ha expirado.";

                return View();
            }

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

            correo = correo.Trim().ToLowerInvariant();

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

        // ==========================================
        // GENERAR HASH DEL TOKEN
        // ==========================================

        private static string ObtenerHashToken(string token)
        {
            return Convert.ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(token)));
        }

        // ==========================================
        // VALIDAR FORMATO DEL TOKEN
        // ==========================================

        private static bool TokenTieneFormatoValido(string? token)
        {
            return !string.IsNullOrWhiteSpace(token) &&
                   token.Length == 64 &&
                   token.All(Uri.IsHexDigit);
        }

        // ==========================================
        // COMPROBAR QUE EL TOKEN COINCIDA
        // ==========================================

        private static bool TokenValido(
            string? tokenGuardado,
            string tokenRecibido)
        {
            if (string.IsNullOrEmpty(tokenGuardado))
                return false;

            byte[] guardado =
                Encoding.UTF8.GetBytes(tokenGuardado);

            byte[] recibido =
                Encoding.UTF8.GetBytes(tokenRecibido);

            return guardado.Length == recibido.Length &&
                   CryptographicOperations.FixedTimeEquals(
                       guardado,
                       recibido);
        }
        [Authorize]
[HttpGet]
public IActionResult AccesoDenegado()
{
    return View();
}
    }
}
