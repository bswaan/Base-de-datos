
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.ViewModels;
using MAJ_DB.Models.ViewModels;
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

        // Listado de instancias registradas.
        public async Task<IActionResult> Index()
        {
            var instancias = await _context.InstanciasServidor
                .AsNoTracking()
                .OrderBy(i => i.Alias)
                .ToListAsync();

            var listado = new List<ServidorListadoViewModel>();

            foreach (var instancia in instancias)
            {
                var servidor = new ServidorListadoViewModel
                {
                    Instancia = instancia
                };

                // Recuperar el último registro de monitoreo.
                var historial = await _context.HistorialMonitoreo
                    .AsNoTracking()
                    .Where(h => h.IdInstancia == instancia.IdInstancia)
                    .OrderByDescending(h => h.FechaChequeo)
                    .Select(h => new
                    {
                        h.Estado,
                        h.HealthScore,
                        h.FechaChequeo
                    })
                    .FirstOrDefaultAsync();

                if (historial != null)
                {
                    servidor.HealthScore = historial.HealthScore;
                    servidor.UltimoChequeo = historial.FechaChequeo;
                    servidor.EstadoMonitoreo = historial.Estado;
                }

                try
                {
                    bool esLocalDB = instancia.Servidor.Trim().StartsWith(
                        "(localdb)\\",
                        StringComparison.OrdinalIgnoreCase);

                    var constructor = new SqlConnectionStringBuilder
                    {
                        DataSource = esLocalDB
                            ? instancia.Servidor.Trim()
                            : $"{instancia.Servidor},{instancia.Puerto}",

                        Encrypt = instancia.Encrypt,
                        TrustServerCertificate = instancia.TrustServerCertificate,
                        ConnectTimeout = 10
                    };

                    if (esLocalDB &&
                        instancia.TipoAutenticacion != "Windows")
                    {
                        throw new InvalidOperationException(
                            "LocalDB requiere autenticación de Windows.");
                    }

                    if (instancia.TipoAutenticacion == "Windows")
                    {
                        constructor.IntegratedSecurity = true;
                    }
                    else if (instancia.TipoAutenticacion == "SQL")
                    {
                        if (string.IsNullOrWhiteSpace(instancia.PasswordCifrado))
                        {
                            throw new InvalidOperationException(
                                "No hay credenciales registradas.");
                        }

                        constructor.UserID = instancia.UsuarioConexion;

                        constructor.Password = _protector.Unprotect(
                            instancia.PasswordCifrado);
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            "Tipo de autenticación no válido.");
                    }

                    using var conexion = new SqlConnection(
                        constructor.ConnectionString);

                    await conexion.OpenAsync();

                    const string consulta = @"
                        SELECT
                            CAST(SERVERPROPERTY('ProductVersion') AS NVARCHAR(128))
                                AS VersionMotor,

                            CAST(SERVERPROPERTY('Edition') AS NVARCHAR(128))
                                AS EdicionMotor,

                            (
                                SELECT COUNT(*)
                                FROM sys.databases
                                WHERE database_id > 4
                            ) AS NumeroBasesDatos;";

                    using var comando = new SqlCommand(consulta, conexion);

                    using var lector = await comando.ExecuteReaderAsync();

                    if (await lector.ReadAsync())
                    {
                        servidor.VersionMotor =
                            lector["VersionMotor"]?.ToString()
                            ?? "No disponible";

                        servidor.EdicionMotor =
                            lector["EdicionMotor"]?.ToString()
                            ?? "No disponible";

                        servidor.NumeroBasesDatos =
                            Convert.ToInt32(lector["NumeroBasesDatos"]);
                    }

                    // La conexión actual fue exitosa.
                    if (historial == null)
                    {
                        servidor.EstadoMonitoreo = "Conectado";
                    }
                }
                catch (Exception)
                {
                    servidor.EstadoMonitoreo = "Desconectado";

                    servidor.VersionMotor = "No disponible";
                    servidor.EdicionMotor = "No disponible";
                    servidor.NumeroBasesDatos = 0;
                }

                listado.Add(servidor);
            }

            return View(listado);
        }

        // Mostrar formulario de registro.
        [HttpGet]
        public IActionResult Crear()
        {
            return View(new CrearServidorViewModel());
        }

        // Probar conexión con un servidor SQL.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProbarConexion(
            CrearServidorViewModel modelo)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(modelo.Servidor))
                {
                    return Json(new
                    {
                        exito = false,
                        mensaje = "Ingresa el nombre o dirección del servidor."
                    });
                }

                var servidorIngresado = modelo.Servidor.Trim();

                // Detectar si se trata de una instancia LocalDB.
                bool esLocalDB = servidorIngresado.StartsWith(
                    "(localdb)\\",
                    StringComparison.OrdinalIgnoreCase);

                var constructor = new SqlConnectionStringBuilder
                {
                    DataSource = esLocalDB
                        ? servidorIngresado
                        : $"{servidorIngresado},{modelo.Puerto}",

                    Encrypt = modelo.Encrypt,
                    TrustServerCertificate = modelo.TrustServerCertificate,
                    ConnectTimeout = 10
                };

                // LocalDB requiere autenticación de Windows.
                if (esLocalDB &&
                    modelo.TipoAutenticacion != "Windows")
                {
                    return Json(new
                    {
                        exito = false,
                        mensaje = "LocalDB requiere autenticación de Windows."
                    });
                }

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

        // Guardar nueva instancia.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(
            CrearServidorViewModel modelo)
        {
            // Validar plataforma.
            if (modelo.Plataforma != "SQL Server")
            {
                ModelState.AddModelError(
                    nameof(modelo.Plataforma),
                    "Selecciona una plataforma válida.");
            }

            // Validar autenticación.
            if (modelo.TipoAutenticacion != "Windows" &&
                modelo.TipoAutenticacion != "SQL")
            {
                ModelState.AddModelError(
                    nameof(modelo.TipoAutenticacion),
                    "Selecciona un tipo de autenticación válido.");
            }

            bool esLocalDB = !string.IsNullOrWhiteSpace(modelo.Servidor) &&
                modelo.Servidor.Trim().StartsWith(
                    "(localdb)\\",
                    StringComparison.OrdinalIgnoreCase);

            // LocalDB requiere autenticación de Windows.
            if (esLocalDB && modelo.TipoAutenticacion != "Windows")
            {
                ModelState.AddModelError(
                    nameof(modelo.TipoAutenticacion),
                    "LocalDB requiere autenticación de Windows.");
            }

            // Validar credenciales cuando se utiliza autenticación SQL.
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

            // Validar que el alias no esté registrado.
            var aliasNormalizado = modelo.Alias?.Trim();

            if (!string.IsNullOrWhiteSpace(aliasNormalizado))
            {
                bool aliasExiste = await _context.InstanciasServidor
                    .AnyAsync(i =>
                        i.Alias.ToUpper() == aliasNormalizado.ToUpper());

                if (aliasExiste)
                {
                    ModelState.AddModelError(
                        nameof(modelo.Alias),
                        "Ya existe una instancia registrada con ese alias.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(modelo);
            }

            // Construir la cadena de conexión.
            var servidorIngresado = modelo.Servidor.Trim();

            var constructor = new SqlConnectionStringBuilder
            {
                DataSource = esLocalDB
                    ? servidorIngresado
                    : $"{servidorIngresado},{modelo.Puerto}",

                Encrypt = modelo.Encrypt,
                TrustServerCertificate = modelo.TrustServerCertificate,
                ConnectTimeout = 10
            };

            if (modelo.TipoAutenticacion == "Windows")
            {
                constructor.IntegratedSecurity = true;
            }
            else
            {
                constructor.UserID = modelo.UsuarioConexion!.Trim();
                constructor.Password = modelo.Password!;
            }

            // Verificar la conexión antes de registrar el servidor.
            try
            {
                using var conexion = new SqlConnection(
                    constructor.ConnectionString);

                await conexion.OpenAsync();
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "No se pudo conectar con el servidor. Verifica la dirección, el puerto y las credenciales.");

                return View(modelo);
            }

            // Cifrar la contraseña antes de guardarla.
            string? passwordProtegido = null;

            if (modelo.TipoAutenticacion == "SQL")
            {
                passwordProtegido = _protector.Protect(
                    modelo.Password!);
            }

            // Crear la instancia.
            var nuevaInstancia = new InstanciaServidor
            {
                Alias = aliasNormalizado!,
                Servidor = servidorIngresado,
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

            TempData["Mensaje"] =
                "Servidor registrado correctamente. La conexión fue verificada.";

            return RedirectToAction(nameof(Index));
        }

        // Editar etiquetas de un servidor existente.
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
