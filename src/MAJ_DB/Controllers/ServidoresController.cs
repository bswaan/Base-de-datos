
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.ViewModels;
using Microsoft.Data.SqlClient;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class ServidoresController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly IDataProtector _protector;

        public ServidoresController(
            MAJDBContext context,
            IDataProtectionProvider dataProtectionProvider)
        {
            _context = context;

            _protector = dataProtectionProvider.CreateProtector(
                "MAJ_DB.CredencialesServidor.v1");
        }

        // Listado de instancias registradas
        public async Task<IActionResult> Index()
        {
            var instancias = await _context.InstanciasServidor
                .AsNoTracking()
                .OrderBy(i => i.Alias)
                .ToListAsync();

            return View(instancias);
        }

        // Mostrar formulario de registro
        [HttpGet]
        public IActionResult Crear()
        {
            return View(new CrearServidorViewModel());
        }

        // Probar conexión con un servidor SQL
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProbarConexion(
            CrearServidorViewModel modelo)
        {
            try
            {
                var constructor = new SqlConnectionStringBuilder
                {
                    DataSource = $"{modelo.Servidor},{modelo.Puerto}",
                    Encrypt = modelo.Encrypt,
                    TrustServerCertificate = modelo.TrustServerCertificate,
                    ConnectTimeout = 5
                };

                if (modelo.TipoAutenticacion == "Windows")
                {
                    constructor.IntegratedSecurity = true;
                }
                else if (modelo.TipoAutenticacion == "SQL")
                {
                    if (string.IsNullOrWhiteSpace(modelo.UsuarioConexion) ||
                        string.IsNullOrWhiteSpace(modelo.Password))
                    {
                        return Json(new
                        {
                            exito = false,
                            mensaje = "Ingresa el usuario y la contraseña de SQL Server."
                        });
                    }

                    constructor.UserID = modelo.UsuarioConexion;
                    constructor.Password = modelo.Password;
                }
                else
                {
                    return Json(new
                    {
                        exito = false,
                        mensaje = "Selecciona un tipo de autenticación válido."
                    });
                }

                using var conexion = new SqlConnection(
                    constructor.ConnectionString);

                await conexion.OpenAsync();

                return Json(new
                {
                    exito = true,
                    mensaje = "¡Conexión exitosa con el servidor!"
                });
            }
            catch (Exception)
            {
                return Json(new
                {
                    exito = false,
                    mensaje = "No se pudo establecer la conexión. Verifica el servidor, puerto y credenciales."
                });
            }
        }

        // Guardar nueva instancia
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(
            CrearServidorViewModel modelo)
        {
            if (modelo.TipoAutenticacion == "SQL")
            {
                if (string.IsNullOrWhiteSpace(modelo.UsuarioConexion))
                {
                    ModelState.AddModelError(
                        nameof(modelo.UsuarioConexion),
                        "El usuario es obligatorio para la autenticación SQL.");
                }

                if (string.IsNullOrWhiteSpace(modelo.Password))
                {
                    ModelState.AddModelError(
                        nameof(modelo.Password),
                        "La contraseña es obligatoria para la autenticación SQL.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(modelo);
            }

            string? passwordProtegido = null;

            if (modelo.TipoAutenticacion == "SQL")
            {
                passwordProtegido = _protector.Protect(
                    modelo.Password!);
            }

            var nuevaInstancia = new InstanciaServidor
            {
                Alias = modelo.Alias.Trim(),
                Servidor = modelo.Servidor.Trim(),
                Puerto = modelo.Puerto,
                Plataforma = modelo.Plataforma,
                TipoAutenticacion = modelo.TipoAutenticacion,

                UsuarioConexion = modelo.TipoAutenticacion == "SQL"
                    ? modelo.UsuarioConexion?.Trim()
                    : null,

                PasswordCifrado = passwordProtegido,
                Encrypt = modelo.Encrypt,
                TrustServerCertificate = modelo.TrustServerCertificate,
                Activa = true,
                FechaRegistro = DateTime.Now,
                Etiquetas = modelo.Etiquetas?.Trim() ?? string.Empty
            };

            _context.InstanciasServidor.Add(nuevaInstancia);

            await _context.SaveChangesAsync();

            TempData["Mensaje"] = "Servidor registrado correctamente.";

            return RedirectToAction(nameof(Index));
        }

        // Editar etiquetas de un servidor existente
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarEtiquetas(
            int id,
            string etiquetas)
        {
            if (etiquetas == null || etiquetas.Length > 300)
            {
                TempData["Error"] =
                    "Las etiquetas no pueden superar los 300 caracteres.";

                return RedirectToAction(nameof(Index));
            }

            var servidor = await _context.InstanciasServidor
                .FirstOrDefaultAsync(s => s.IdInstancia == id);

            if (servidor == null)
            {
                return NotFound();
            }

            servidor.Etiquetas = etiquetas.Trim();

            await _context.SaveChangesAsync();

            TempData["Mensaje"] =
                "Las etiquetas se actualizaron correctamente.";

            return RedirectToAction(nameof(Index));
        }
    }
}
