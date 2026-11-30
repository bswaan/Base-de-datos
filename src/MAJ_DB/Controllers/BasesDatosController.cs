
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

        public BasesDatosController(
            MAJDBContext context,
            IDataProtectionProvider dataProtectionProvider)
        {
            _context = context;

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

            try
            {
                var constructor = new SqlConnectionStringBuilder
                {
                    DataSource = $"127.0.0.1,{servidor.Puerto}",
                    Encrypt = false,
                    TrustServerCertificate = true,
                    ConnectTimeout = 10
                };

                if (servidor.TipoAutenticacion == "Windows")
                {
                    constructor.IntegratedSecurity = true;
                }
                else if (servidor.TipoAutenticacion == "SQL")
                {
                    if (string.IsNullOrEmpty(servidor.PasswordCifrado))
                    {
                        throw new InvalidOperationException(
                            "El servidor no tiene credenciales registradas.");
                    }

                    constructor.UserID = servidor.UsuarioConexion;
                    constructor.Password = _protector.Unprotect(
                        servidor.PasswordCifrado);
                }
                else
                {
                    throw new InvalidOperationException(
                        "Tipo de autenticación no válido.");
                }

                var basesDatos = new List<object>();

                using var conexion = new SqlConnection(
                    constructor.ConnectionString);

                await conexion.OpenAsync();

                // Obtener las bases de datos de la instancia.
                var listaBases = new List<(string Nombre, string Estado, string Modelo)>();

                using (var comandoLista = new SqlCommand(
                    @"SELECT
                        name,
                        state_desc,
                        recovery_model_desc
                      FROM sys.databases
                      ORDER BY name;",
                    conexion))
                using (var lectorLista = await comandoLista.ExecuteReaderAsync())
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
                return Content(
                    $"Tipo de error: {ex.GetType().Name}\n" +
                    $"Mensaje: {ex.Message}\n" +
                    $"Error interno: {ex.InnerException?.Message}");
            }
        }
    }
}
