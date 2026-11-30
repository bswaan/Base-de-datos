
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class BasesDatosController : Controller
    {
        private readonly MAJDBContext _context;
        private readonly IDataProtector _protector;
        private readonly ILogger<BasesDatosController> _logger;

        public BasesDatosController(
            MAJDBContext context,
            IDataProtectionProvider dataProtectionProvider,
            ILogger<BasesDatosController> logger)
        {
            _context = context;
            _logger = logger;

            _protector = dataProtectionProvider.CreateProtector(
                "MAJ_DB.CredencialesServidor.v1");
        }

        public async Task<IActionResult> Index(int id)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.IdInstancia == id);

            if (servidor == null)
            {
                return NotFound("No se encontró la instancia.");
            }

            if (!servidor.Activa)
            {
                return BadRequest("La instancia se encuentra desactivada.");
            }

            try
            {
                string servidorIngresado = servidor.Servidor.Trim();

                // Detectar si es una instancia LocalDB.
                bool esLocalDB = servidorIngresado.StartsWith(
                    "(localdb)\\",
                    StringComparison.OrdinalIgnoreCase);

                var constructor = new SqlConnectionStringBuilder
                {
                    DataSource = esLocalDB
                        ? servidorIngresado
                        : $"{servidorIngresado},{servidor.Puerto}",

                    Encrypt = servidor.Encrypt,
                    TrustServerCertificate = servidor.TrustServerCertificate,
                    ConnectTimeout = 10
                };

                // Configurar autenticación.
                if (servidor.TipoAutenticacion == "Windows")
                {
                    constructor.IntegratedSecurity = true;
                }
                else if (servidor.TipoAutenticacion == "SQL")
                {
                    if (esLocalDB)
                    {
                        return BadRequest(
                            "LocalDB requiere autenticación de Windows.");
                    }

                    if (string.IsNullOrWhiteSpace(servidor.PasswordCifrado))
                    {
                        throw new InvalidOperationException(
                            "La instancia no tiene credenciales registradas.");
                    }

                    constructor.UserID = servidor.UsuarioConexion;

                    constructor.Password = _protector.Unprotect(
                        servidor.PasswordCifrado);
                }
                else
                {
                    return BadRequest(
                        "El tipo de autenticación no es válido.");
                }

                var basesDatos = new List<object>();

                using var conexion = new SqlConnection(
                    constructor.ConnectionString);

                await conexion.OpenAsync();

                // Obtener las bases de datos de la instancia.
                var listaBases =
                    new List<(string Nombre, string Estado, string Modelo)>();

                using (var comandoLista = new SqlCommand(
                    @"SELECT
                        name,
                        state_desc,
                        recovery_model_desc
                      FROM sys.databases
                      ORDER BY name;",
                    conexion))
                using (var lectorLista =
                    await comandoLista.ExecuteReaderAsync())
                {
                    while (await lectorLista.ReadAsync())
                    {
                        listaBases.Add((
                            lectorLista["name"].ToString()!,
                            lectorLista["state_desc"].ToString()!,
                            lectorLista["recovery_model_desc"].ToString()!
                        ));
                    }
                }

                // Consultar el espacio de cada base de datos.
                foreach (var bd in listaBases)
                {
                    decimal? tamanoMB = null;
                    decimal? espacioUtilizadoMB = null;
                    decimal? espacioLibreMB = null;

                    if (bd.Estado == "ONLINE")
                    {
                        // Escapar el nombre para utilizarlo como identificador SQL.
                        string nombreSeguro = bd.Nombre.Replace("]", "]]");

                        using var comandoEspacio = new SqlCommand(
                            $@"USE [{nombreSeguro}];

                              SELECT
                                CAST(
                                    COALESCE(SUM(size), 0) * 8.0 / 1024
                                    AS DECIMAL(18,2)
                                ) AS TamanoMB,

                                CAST(
                                    COALESCE(
                                        SUM(FILEPROPERTY(name, 'SpaceUsed')), 0
                                    ) * 8.0 / 1024
                                    AS DECIMAL(18,2)
                                ) AS EspacioUtilizadoMB,

                                CAST(
                                    COALESCE(
                                        SUM(size - FILEPROPERTY(name, 'SpaceUsed')), 0
                                    ) * 8.0 / 1024
                                    AS DECIMAL(18,2)
                                ) AS EspacioLibreMB

                              FROM sys.database_files;",
                            conexion);

                        using var lectorEspacio =
                            await comandoEspacio.ExecuteReaderAsync();

                        if (await lectorEspacio.ReadAsync())
                        {
                            tamanoMB = Convert.ToDecimal(
                                lectorEspacio["TamanoMB"]);

                            espacioUtilizadoMB = Convert.ToDecimal(
                                lectorEspacio["EspacioUtilizadoMB"]);

                            espacioLibreMB = Convert.ToDecimal(
                                lectorEspacio["EspacioLibreMB"]);
                        }
                    }

                    basesDatos.Add(new
                    {
                        Nombre = bd.Nombre,
                        Estado = bd.Estado,
                        ModeloRecuperacion = bd.Modelo,
                        TamanoMB = tamanoMB,
                        EspacioUtilizadoMB = espacioUtilizadoMB,
                        EspacioLibreMB = espacioLibreMB
                    });
                }

                ViewBag.AliasServidor = servidor.Alias;
                ViewBag.IdInstancia = servidor.IdInstancia;

                return View(basesDatos);
            }
            catch (Exception ex)
            {
                // Guardar los detalles del error en el registro interno.
                _logger.LogError(
                    ex,
                    "Error al consultar las bases de datos de la instancia {IdInstancia}.",
                    id);

                // No exponer información interna al usuario.
                return Content(
                    "No fue posible consultar las bases de datos. " +
                    "Verifica la conexión y las credenciales del servidor.");
            }
        }
    }
}
