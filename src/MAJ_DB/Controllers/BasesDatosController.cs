
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Models;
using MAJ_DB.Models.ViewModels;
using System.IO;
using System.Security.Claims;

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


        // Comprueba si el usuario puede consultar una instancia.
        private async Task<bool> PuedeVerInstanciaAsync(int idInstancia)
        {
            if (User.IsInRole("Administrador"))
                return true;

            var idUsuarioTexto = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(idUsuarioTexto, out int idUsuario))
                return false;

            return await _context.PermisosInstancia.AnyAsync(p =>
                p.IdUsuario == idUsuario &&
                p.IdInstancia == idInstancia &&
                (p.PuedeVer || p.PuedeAdministrar) &&
                (p.FechaExpiracion == null ||
                 p.FechaExpiracion > DateTime.UtcNow));
        }

        // Comprueba si el usuario puede modificar una instancia.
        private async Task<bool> PuedeAdministrarInstanciaAsync(int idInstancia)
        {
            if (User.IsInRole("Administrador"))
                return true;

            var idUsuarioTexto = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(idUsuarioTexto, out int idUsuario))
                return false;

            return await _context.PermisosInstancia.AnyAsync(p =>
                p.IdUsuario == idUsuario &&
                p.IdInstancia == idInstancia &&
                p.PuedeAdministrar &&
                (p.FechaExpiracion == null ||
                 p.FechaExpiracion > DateTime.UtcNow));
        }


public async Task<IActionResult> Index(int id)
{
    // Si se entra desde el menú sin seleccionar una instancia.
    if (id <= 0)
    {
        ViewBag.SinServidor = true;
        return View(new List<object>());
    }

    ViewBag.SinServidor = false;

    if (!await PuedeVerInstanciaAsync(id))
        return NotFound("No se encontró la instancia o no tienes permiso para consultarla.");

    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    ViewBag.PuedeAdministrar =
        await PuedeAdministrarInstanciaAsync(id);

    if (!servidor.Activa)
        return BadRequest("La instancia se encuentra desactivada.");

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

        // Obtener las bases de datos y detectar los snapshots.
        var listaBases = new List<(
            int Id,
            string Nombre,
            string Estado,
            string Modelo,
            int? IdBaseOriginal,
            string? NombreBaseOriginal)>();

        using (var comandoLista = new SqlCommand(
            @"SELECT
                d.database_id,
                d.name,
                d.state_desc,
                d.recovery_model_desc,
                d.source_database_id,
                original.name AS NombreBaseOriginal
            FROM sys.databases d
            LEFT JOIN sys.databases original
                ON d.source_database_id = original.database_id
            ORDER BY d.name;",
            conexion))
        using (var lectorLista =
            await comandoLista.ExecuteReaderAsync())
        {
            while (await lectorLista.ReadAsync())
            {
                int? idBaseOriginal =
                    lectorLista["source_database_id"] == DBNull.Value
                        ? null
                        : Convert.ToInt32(
                            lectorLista["source_database_id"]);

                string? nombreBaseOriginal =
                    lectorLista["NombreBaseOriginal"] == DBNull.Value
                        ? null
                        : lectorLista["NombreBaseOriginal"].ToString();

                listaBases.Add((
                    Convert.ToInt32(lectorLista["database_id"]),
                    lectorLista["name"].ToString()!,
                    lectorLista["state_desc"].ToString()!,
                    lectorLista["recovery_model_desc"].ToString()!,
                    idBaseOriginal,
                    nombreBaseOriginal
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
                try
                {
                    // Escapar el nombre como identificador SQL.
                    string nombreSeguro =
                        bd.Nombre.Replace("]", "]]");

                    using var comandoEspacio = new SqlCommand(
                        $@"USE [{nombreSeguro}];

                        SELECT
                            CAST(
                                COALESCE(SUM(size), 0) * 8.0 / 1024
                                AS DECIMAL(18,2)
                            ) AS TamanoMB,

                            CAST(
                                COALESCE(
                                    SUM(FILEPROPERTY(name, 'SpaceUsed')),
                                    0
                                ) * 8.0 / 1024
                                AS DECIMAL(18,2)
                            ) AS EspacioUtilizadoMB,

                            CAST(
                                COALESCE(
                                    SUM(
                                        size - FILEPROPERTY(
                                            name, 'SpaceUsed'
                                        )
                                    ),
                                    0
                                ) * 8.0 / 1024
                                AS DECIMAL(18,2)
                            ) AS EspacioLibreMB

                        FROM sys.database_files
                        WHERE type = 0;",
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
                catch (SqlException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "No fue posible consultar el espacio de la base {BaseDatos}.",
                        bd.Nombre);
                }
            }

            // Guardar historial solamente para bases de usuario
            // que no sean snapshots y tengan mediciones válidas.
            if (bd.Id > 4 &&
                !bd.IdBaseOriginal.HasValue &&
                tamanoMB.HasValue &&
                espacioUtilizadoMB.HasValue &&
                espacioLibreMB.HasValue)
            {
                _context.HistorialAlmacenamiento.Add(
                    new HistorialAlmacenamiento
                    {
                        IdInstancia = servidor.IdInstancia,
                        NombreBaseDatos = bd.Nombre,
                        TamanoMB = tamanoMB.Value,
                        EspacioUtilizadoMB = espacioUtilizadoMB.Value,
                        EspacioLibreMB = espacioLibreMB.Value,
                        FechaRegistro = DateTime.Now
                    });
            }

            // Agregar información para mostrarla en la vista.
            basesDatos.Add(new
            {
                Nombre = bd.Nombre,
                Estado = bd.Estado,
                ModeloRecuperacion = bd.Modelo,
                TamanoMB = tamanoMB,
                EspacioUtilizadoMB = espacioUtilizadoMB,
                EspacioLibreMB = espacioLibreMB,
                EsSnapshot = bd.IdBaseOriginal.HasValue,
                NombreBaseOriginal = bd.NombreBaseOriginal
            });
        }

        // Guardar las mediciones obtenidas.
        await _context.SaveChangesAsync();

        ViewBag.AliasServidor = servidor.Alias;
        ViewBag.IdInstancia = servidor.IdInstancia;

        return View(basesDatos);
    }
    catch (Exception ex)
    {
        _logger.LogError(
            ex,
            "Error al consultar las bases de datos de la instancia {IdInstancia}.",
            id);

        return Content(
            "No fue posible consultar las bases de datos. " +
            "Verifica la conexión y las credenciales del servidor.");
    }
}


[HttpGet]
public async Task<IActionResult> ExplorarSnapshot(
    int id,
    string nombreSnapshot)
{
    if (!await PuedeVerInstanciaAsync(id))
        return NotFound("No se encontró la instancia o no tienes permiso.");

    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    if (string.IsNullOrWhiteSpace(nombreSnapshot))
        return BadRequest("Debes indicar un snapshot.");

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        string? nombreBaseOriginal = null;
        string? estado = null;

        // Verificar que realmente sea un snapshot.
        using (var validar = new SqlCommand(
            @"SELECT
                b.name AS NombreBaseOriginal,
                s.state_desc AS Estado
              FROM sys.databases s
              INNER JOIN sys.databases b
                ON s.source_database_id = b.database_id
              WHERE s.name = @nombre
                AND s.source_database_id IS NOT NULL
                AND s.database_id > 4;",
            conexion))
        {
            validar.Parameters.AddWithValue(
                "@nombre", nombreSnapshot);

            using var lector = await validar.ExecuteReaderAsync();

            if (await lector.ReadAsync())
            {
                nombreBaseOriginal =
                    lector["NombreBaseOriginal"].ToString();

                estado = lector["Estado"].ToString();
            }
        }

       if (nombreBaseOriginal == null)
{
    ViewBag.IdInstancia = id;
    return View("SnapshotNoDisponible");
}
        if (estado != "ONLINE")
            return BadRequest("El snapshot no está disponible.");

        // Cambiar el catálogo de conexión al snapshot.
        conexion.ChangeDatabase(nombreSnapshot);

        var modelo = new ExplorarSnapshotViewModel
        {
            IdInstancia = id,
            AliasServidor = servidor.Alias,
            NombreSnapshot = nombreSnapshot,
            NombreBaseOriginal = nombreBaseOriginal
        };

        // Obtener las tablas y sus esquemas.
        using (var comando = new SqlCommand(
            @"SELECT
                sc.name AS Esquema,
                t.name AS NombreTabla
              FROM sys.tables t
              INNER JOIN sys.schemas sc
                ON t.schema_id = sc.schema_id
              ORDER BY sc.name, t.name;",
            conexion))
        using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                modelo.Tablas.Add(new TablaSnapshotViewModel
                {
                    Esquema = lector["Esquema"].ToString()!,
                    NombreTabla = lector["NombreTabla"].ToString()!
                });
            }
        }

        return View("ExplorarSnapshot", modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al explorar el snapshot {Snapshot}.",
            nombreSnapshot);

        return Content(
            "No fue posible explorar el snapshot: " + ex.Message);
    }
}


[HttpGet]
public async Task<IActionResult> VerTablaSnapshot(
    int id,
    string nombreSnapshot,
    string esquema,
    string nombreTabla)
{
    if (!await PuedeVerInstanciaAsync(id))
        return NotFound("No se encontró la instancia o no tienes permiso.");

    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    if (string.IsNullOrWhiteSpace(nombreSnapshot) ||
        string.IsNullOrWhiteSpace(esquema) ||
        string.IsNullOrWhiteSpace(nombreTabla))
    {
        return BadRequest("Faltan datos para consultar la tabla.");
    }

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        string? nombreBaseOriginal = null;
        string? estado = null;

        // Validar nuevamente el snapshot.
        using (var validar = new SqlCommand(
            @"SELECT
                b.name AS NombreBaseOriginal,
                s.state_desc AS Estado
              FROM sys.databases s
              INNER JOIN sys.databases b
                ON s.source_database_id = b.database_id
              WHERE s.name = @nombre
                AND s.source_database_id IS NOT NULL
                AND s.database_id > 4;",
            conexion))
        {
            validar.Parameters.AddWithValue(
                "@nombre", nombreSnapshot);

            using var lector = await validar.ExecuteReaderAsync();

            if (await lector.ReadAsync())
            {
                nombreBaseOriginal =
                    lector["NombreBaseOriginal"].ToString();

                estado = lector["Estado"].ToString();
            }
        }

      if (nombreBaseOriginal == null)
{
    ViewBag.IdInstancia = id;
    return View("SnapshotNoDisponible");
}

        if (estado != "ONLINE")
            return BadRequest("El snapshot no está disponible.");

        conexion.ChangeDatabase(nombreSnapshot);

        // Comprobar que la tabla pertenece al snapshot.
        using (var validarTabla = new SqlCommand(
            @"SELECT COUNT(*)
              FROM sys.tables t
              INNER JOIN sys.schemas s
                ON t.schema_id = s.schema_id
              WHERE s.name = @esquema
                AND t.name = @tabla;",
            conexion))
        {
            validarTabla.Parameters.AddWithValue("@esquema", esquema);
            validarTabla.Parameters.AddWithValue("@tabla", nombreTabla);

            int existe = Convert.ToInt32(
                await validarTabla.ExecuteScalarAsync());

            if (existe == 0)
                return NotFound("La tabla no existe en este snapshot.");
        }

        var modelo = new DatosTablaSnapshotViewModel
        {
            IdInstancia = id,
            AliasServidor = servidor.Alias,
            NombreSnapshot = nombreSnapshot,
            NombreBaseOriginal = nombreBaseOriginal,
            Esquema = esquema,
            NombreTabla = nombreTabla
        };

        // Escapar los identificadores SQL.
        string esquemaSeguro = esquema.Replace("]", "]]");
        string tablaSegura = nombreTabla.Replace("]", "]]");

        // Consultar como máximo 100 registros.
        using (var comando = new SqlCommand(
            $@"SELECT TOP (100) *
               FROM [{esquemaSeguro}].[{tablaSegura}];",
            conexion))
        using (var lector = await comando.ExecuteReaderAsync())
        {
            for (int i = 0; i < lector.FieldCount; i++)
            {
                modelo.Columnas.Add(lector.GetName(i));
            }

            while (await lector.ReadAsync())
            {
                var fila = new List<string?>();

                for (int i = 0; i < lector.FieldCount; i++)
                {
                    object valor = lector.GetValue(i);

                    if (valor == DBNull.Value)
                    {
                        fila.Add(null);
                    }
                    else if (valor is byte[] bytes)
                    {
                        fila.Add(Convert.ToBase64String(bytes));
                    }
                    else
                    {
                        fila.Add(Convert.ToString(valor));
                    }
                }

                modelo.Registros.Add(fila);
            }
        }

        return View("VerTablaSnapshot", modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al consultar la tabla {Tabla} del snapshot {Snapshot}.",
            nombreTabla, nombreSnapshot);

        return Content(
            "No fue posible consultar la tabla: " + ex.Message);
    }
}

public async Task<IActionResult> Crecimiento(
    int id,
    string? nombreBaseDatos)
{
            if (!await PuedeVerInstanciaAsync(id))
                return NotFound("No se encontró la instancia o no tienes permiso para consultarla.");


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    var nombresSistema = new[]
    {
        "master",
        "model",
        "msdb",
        "tempdb"
    };

    var basesDisponibles = await _context.HistorialAlmacenamiento
        .AsNoTracking()
        .Where(h => h.IdInstancia == id &&
                    !nombresSistema.Contains(h.NombreBaseDatos))
        .Select(h => h.NombreBaseDatos)
        .Distinct()
        .OrderBy(n => n)
        .ToListAsync();

    var modelo = new CrecimientoAlmacenamientoViewModel
    {
        IdInstancia = id,
        AliasServidor = servidor.Alias,
        BasesDatosDisponibles = basesDisponibles
    };

    if (!basesDisponibles.Any())
        return View(modelo);

    if (string.IsNullOrWhiteSpace(nombreBaseDatos) ||
        !basesDisponibles.Contains(nombreBaseDatos))
    {
        nombreBaseDatos = basesDisponibles.First();
    }

    modelo.NombreBaseDatos = nombreBaseDatos;

    var historial = await _context.HistorialAlmacenamiento
        .AsNoTracking()
        .Where(h => h.IdInstancia == id &&
                    h.NombreBaseDatos == nombreBaseDatos)
        .OrderBy(h => h.FechaRegistro)
        .ToListAsync();

    modelo.Mediciones = historial.Select(h =>
        new MedicionAlmacenamientoViewModel
        {
            FechaRegistro = h.FechaRegistro,
            TamanoMB = h.TamanoMB,
            EspacioUtilizadoMB = h.EspacioUtilizadoMB,
            EspacioLibreMB = h.EspacioLibreMB
        }).ToList();

    if (historial.Any())
    {
        var ultimaMedicion = historial.Last();

        // Capacidad actualmente asignada.
        modelo.CapacidadTotalMB = ultimaMedicion.TamanoMB;

        // Espacio libre dentro de los archivos asignados.
        modelo.EspacioDisponibleMB =
            ultimaMedicion.EspacioLibreMB;

        // Porcentaje de ocupación.
        if (ultimaMedicion.TamanoMB > 0)
        {
            modelo.PorcentajeOcupacion = Math.Round(
                (ultimaMedicion.EspacioUtilizadoMB /
                ultimaMedicion.TamanoMB) * 100,
                2);
        }

        modelo.EstadoCapacidad =
            ultimaMedicion.EspacioLibreMB > 0
                ? "Capacidad disponible"
                : "Sin espacio libre asignado";
    }

    if (historial.Count >= 2)
    {
        var primeraMedicion = historial.First();
        var ultimaMedicion = historial.Last();

        var tiempoTranscurrido =
            ultimaMedicion.FechaRegistro -
            primeraMedicion.FechaRegistro;

        var crecimiento =
            ultimaMedicion.EspacioUtilizadoMB -
            primeraMedicion.EspacioUtilizadoMB;

        modelo.CrecimientoMB = Math.Round(crecimiento, 2);

        if (tiempoTranscurrido.TotalHours >= 24)
        {
            decimal diasTranscurridos =
                (decimal)tiempoTranscurrido.TotalDays;

            decimal crecimientoDiario =
                crecimiento / diasTranscurridos;

            modelo.CrecimientoPromedioDiarioMB =
                Math.Round(crecimientoDiario, 2);

            modelo.Proyeccion30DiasMB = Math.Round(
                ultimaMedicion.EspacioUtilizadoMB +
                (crecimientoDiario * 30),
                2);

            modelo.EstadoProyeccion =
                crecimientoDiario > 0
                    ? "Proyección disponible"
                    : "Sin crecimiento positivo";

            // Estimar los días para consumir el espacio
            // libre actualmente asignado.
            if (crecimientoDiario > 0)
            {
                if (ultimaMedicion.EspacioLibreMB > 0)
                {
                    modelo.DiasEstimadosAgotarCapacidad =
                        Math.Round(
                            ultimaMedicion.EspacioLibreMB /
                            crecimientoDiario,
                            2);
                }
                else
                {
                    modelo.DiasEstimadosAgotarCapacidad = 0;
                }
            }
        }
        else
        {
            modelo.EstadoProyeccion =
                "Se requieren mediciones separadas por al menos 24 horas.";
        }
    }
    else
    {
        modelo.EstadoProyeccion =
            "Se necesitan al menos dos mediciones.";
    }

    return View(modelo);
}

private SqlConnection CrearConexionServidor(InstanciaServidor servidor)
{
    string servidorIngresado = servidor.Servidor.Trim();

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
        ConnectTimeout = 15
    };

    if (servidor.TipoAutenticacion == "Windows")
    {
        constructor.IntegratedSecurity = true;
    }
   else if (servidor.TipoAutenticacion == "SQL")
{
    if (esLocalDB)
        throw new InvalidOperationException(
            "LocalDB requiere autenticación de Windows.");

    if (string.IsNullOrWhiteSpace(servidor.UsuarioConexion))
        throw new InvalidOperationException(
            "No se ha registrado el usuario de conexión.");

    if (string.IsNullOrWhiteSpace(servidor.PasswordCifrado))
        throw new InvalidOperationException(
            "La instancia no tiene una contraseña registrada.");

    constructor.UserID = servidor.UsuarioConexion;

    constructor.Password = _protector.Unprotect(
        servidor.PasswordCifrado);
}
    else
    {
        throw new InvalidOperationException(
            "Tipo de autenticación no válido.");
    }

    return new SqlConnection(constructor.ConnectionString);
}

[HttpGet]
public async Task<IActionResult> Copiar(int id)
{
            if (!await PuedeAdministrarInstanciaAsync(id))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        var bases = new List<string>();

        using var comando = new SqlCommand(
            @"SELECT name
              FROM sys.databases
              WHERE database_id > 4
                AND state_desc = 'ONLINE'
              ORDER BY name;",
            conexion);

        using var lector = await comando.ExecuteReaderAsync();

        while (await lector.ReadAsync())
        {
            bases.Add(lector["name"].ToString()!);
        }

        var modelo = new CopiaBaseDatosViewModel
        {
            IdInstancia = id,
            AliasServidor = servidor.Alias,
            BasesDatosDisponibles = bases
        };

        return View(modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al preparar la copia de la instancia {Id}.", id);

        return Content("No fue posible consultar las bases de datos.");
    }
}

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Copiar(CopiaBaseDatosViewModel modelo)
{
            if (!await PuedeAdministrarInstanciaAsync(modelo.IdInstancia))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == modelo.IdInstancia);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    modelo.AliasServidor = servidor.Alias;

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    if (!ModelState.IsValid)
    {
        await CargarBasesDisponibles(modelo, servidor);
        return View(modelo);
    }

    if (string.Equals(
        modelo.NombreBaseDatos,
        modelo.NombreCopia,
        StringComparison.OrdinalIgnoreCase))
    {
        ModelState.AddModelError(
            nameof(modelo.NombreCopia),
            "El nombre de la copia debe ser diferente al original.");

        await CargarBasesDisponibles(modelo, servidor);
        return View(modelo);
    }

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        // Comprobar que la base original existe y está disponible.
        using (var validarOrigen = new SqlCommand(
            @"SELECT COUNT(*)
              FROM sys.databases
              WHERE name = @nombre
                AND database_id > 4
                AND state_desc = 'ONLINE';",
            conexion))
        {
            validarOrigen.Parameters.AddWithValue(
                "@nombre", modelo.NombreBaseDatos);

            int existe = Convert.ToInt32(
                await validarOrigen.ExecuteScalarAsync());

            if (existe == 0)
            {
                ModelState.AddModelError(
                    nameof(modelo.NombreBaseDatos),
                    "La base original no existe o no está disponible.");

                await CargarBasesDisponibles(modelo, servidor);
                return View(modelo);
            }
        }

        // Comprobar que el nombre de destino no esté ocupado.
        using (var validarDestino = new SqlCommand(
            "SELECT DB_ID(@nombre);", conexion))
        {
            validarDestino.Parameters.AddWithValue(
                "@nombre", modelo.NombreCopia);

            if (await validarDestino.ExecuteScalarAsync() != DBNull.Value)
            {
                ModelState.AddModelError(
                    nameof(modelo.NombreCopia),
                    "Ya existe una base de datos con ese nombre.");

                await CargarBasesDisponibles(modelo, servidor);
                return View(modelo);
            }
        }

        // Obtener las rutas predeterminadas de SQL Server.
        string? carpetaRespaldos = null;

        using (var comandoRutas = new SqlCommand(
            @"SELECT CAST(
                SERVERPROPERTY('InstanceDefaultBackupPath')
                AS NVARCHAR(4000));",
            conexion))
        {
            carpetaRespaldos =
                (await comandoRutas.ExecuteScalarAsync())?.ToString();
        }

        if (string.IsNullOrWhiteSpace(carpetaRespaldos))
        {
            throw new InvalidOperationException(
                "SQL Server no tiene configurada una carpeta predeterminada de respaldos.");
        }

        string archivoRespaldo = Path.Combine(
            carpetaRespaldos,
            $"{modelo.NombreCopia}_{Guid.NewGuid():N}.bak");

        string origenSeguro = $"[{modelo.NombreBaseDatos.Replace("]", "]]")}]";
        string destinoSeguro = $"[{modelo.NombreCopia.Replace("]", "]]")}]";

        string rutaRespaldoSQL = archivoRespaldo.Replace("'", "''");

        // Crear respaldo de la base original.
        using (var respaldo = new SqlCommand(
            $@"BACKUP DATABASE {origenSeguro}
               TO DISK = N'{rutaRespaldoSQL}'
               WITH COPY_ONLY, INIT, CHECKSUM, STATS = 10;",
            conexion))
        {
            respaldo.CommandTimeout = 0;
            await respaldo.ExecuteNonQueryAsync();
        }

        // Verificar la integridad del respaldo.
        using (var verificar = new SqlCommand(
            $@"RESTORE VERIFYONLY
               FROM DISK = N'{rutaRespaldoSQL}'
               WITH CHECKSUM;",
            conexion))
        {
            verificar.CommandTimeout = 0;
            await verificar.ExecuteNonQueryAsync();
        }

        // Obtener los archivos lógicos contenidos en el respaldo.
        var archivos = new List<(string Logico, string Tipo, string Fisico)>();

        using (var comandoArchivos = new SqlCommand(
            $@"RESTORE FILELISTONLY
               FROM DISK = N'{rutaRespaldoSQL}';",
            conexion))
        using (var lector = await comandoArchivos.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                archivos.Add((
                    lector["LogicalName"].ToString()!,
                    lector["Type"].ToString()!,
                    lector["PhysicalName"].ToString()!
                ));
            }
        }

        if (archivos.Count == 0 ||
            archivos.Any(a => a.Tipo != "D" && a.Tipo != "L"))
        {
            throw new InvalidOperationException(
                "El respaldo contiene archivos especiales que requieren una configuración de restauración adicional.");
        }

        // Preparar las nuevas rutas de los archivos físicos.
        var movimientos = new List<string>();

        string identificador = Guid.NewGuid().ToString("N");

        int numeroDatos = 0;
        int numeroLogs = 0;

        foreach (var archivo in archivos)
        {
            string? carpetaOriginal =
                Path.GetDirectoryName(archivo.Fisico);

            if (string.IsNullOrWhiteSpace(carpetaOriginal))
            {
                throw new InvalidOperationException(
                    "No se pudo determinar la carpeta de un archivo de la base original.");
            }

            string nuevoNombre;

            if (archivo.Tipo == "D")
            {
                numeroDatos++;

                string extension = numeroDatos == 1
                    ? ".mdf"
                    : ".ndf";

                nuevoNombre =
                    $"{modelo.NombreCopia}_{identificador}_Data{numeroDatos}{extension}";
            }
            else
            {
                numeroLogs++;

                nuevoNombre =
                    $"{modelo.NombreCopia}_{identificador}_Log{numeroLogs}.ldf";
            }

            string nuevaRuta = Path.Combine(
                carpetaOriginal,
                nuevoNombre);

            string logicoSeguro =
                archivo.Logico.Replace("'", "''");

            string rutaSegura =
                nuevaRuta.Replace("'", "''");

            movimientos.Add(
                $"MOVE N'{logicoSeguro}' TO N'{rutaSegura}'");
        }

        // Restaurar con el nombre nuevo.
        string instruccionesMovimiento =
            string.Join(",\n", movimientos);

        using (var restaurar = new SqlCommand(
            $@"RESTORE DATABASE {destinoSeguro}
               FROM DISK = N'{rutaRespaldoSQL}'
               WITH
                   {instruccionesMovimiento},
                   RECOVERY,
                   CHECKSUM,
                   STATS = 10;",
            conexion))
        {
            restaurar.CommandTimeout = 0;
            await restaurar.ExecuteNonQueryAsync();
        }

        // Confirmar que la copia quedó disponible.
        using (var confirmar = new SqlCommand(
            @"SELECT state_desc
              FROM sys.databases
              WHERE name = @nombre;",
            conexion))
        {
            confirmar.Parameters.AddWithValue(
                "@nombre", modelo.NombreCopia);

            var estado = await confirmar.ExecuteScalarAsync();

            if (estado?.ToString() != "ONLINE")
            {
                throw new InvalidOperationException(
                    "La restauración terminó, pero la copia no quedó ONLINE.");
            }
        }

        modelo.OperacionExitosa = true;
        modelo.Mensaje =
            $"La copia '{modelo.NombreCopia}' se creó correctamente.";

        _logger.LogInformation(
            "Se creó la copia {Copia} de {Original} en la instancia {Instancia}.",
            modelo.NombreCopia,
            modelo.NombreBaseDatos,
            modelo.IdInstancia);

        await CargarBasesDisponibles(modelo, servidor);
        return View(modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al copiar la base {BaseDatos}.",
            modelo.NombreBaseDatos);

        modelo.OperacionExitosa = false;
        modelo.Mensaje =
            "No fue posible completar la copia: " + ex.Message;

        await CargarBasesDisponibles(modelo, servidor);
        return View(modelo);
    }
}

private async Task CargarBasesDisponibles(
    CopiaBaseDatosViewModel modelo,
    InstanciaServidor servidor)
{
    using var conexion = CrearConexionServidor(servidor);
    await conexion.OpenAsync();

    modelo.BasesDatosDisponibles.Clear();

    using var comando = new SqlCommand(
        @"SELECT name
          FROM sys.databases
          WHERE database_id > 4
            AND state_desc = 'ONLINE'
          ORDER BY name;",
        conexion);

    using var lector = await comando.ExecuteReaderAsync();

    while (await lector.ReadAsync())
    {
        modelo.BasesDatosDisponibles.Add(
            lector["name"].ToString()!);
    }
}


[HttpGet]
public async Task<IActionResult> Snapshot(int id)
{
           if (!await PuedeAdministrarInstanciaAsync(id))
    return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    var modelo = new SnapshotBaseDatosViewModel
    {
        IdInstancia = id,
        AliasServidor = servidor.Alias
    };

    try
    {
        await CargarDatosSnapshot(modelo, servidor);
        return View(modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al consultar los snapshots de la instancia {Id}.", id);

        return Content("No fue posible consultar los snapshots.");
    }
}


[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> CrearSnapshot(
    SnapshotBaseDatosViewModel modelo)
{
            if (!await PuedeAdministrarInstanciaAsync(modelo.IdInstancia))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == modelo.IdInstancia);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    modelo.AliasServidor = servidor.Alias;

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    if (!ModelState.IsValid)
    {
        await CargarDatosSnapshot(modelo, servidor);
        return View("Snapshot", modelo);
    }

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        // Comprobar que la base original existe y está ONLINE.
        using (var validarOrigen = new SqlCommand(
            @"SELECT COUNT(*)
              FROM sys.databases
              WHERE name = @nombre
                AND database_id > 4
                AND source_database_id IS NULL
                AND state_desc = 'ONLINE';",
            conexion))
        {
            validarOrigen.Parameters.AddWithValue(
                "@nombre", modelo.NombreBaseDatos);

            int existe = Convert.ToInt32(
                await validarOrigen.ExecuteScalarAsync());

            if (existe == 0)
            {
                ModelState.AddModelError(
                    nameof(modelo.NombreBaseDatos),
                    "La base original no existe, no está disponible o es un snapshot.");

                await CargarDatosSnapshot(modelo, servidor);
                return View("Snapshot", modelo);
            }
        }

        // El snapshot debe tener un nombre diferente.
        if (string.Equals(
            modelo.NombreBaseDatos,
            modelo.NombreSnapshot,
            StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(
                nameof(modelo.NombreSnapshot),
                "El nombre del snapshot debe ser diferente al de la base original.");

            await CargarDatosSnapshot(modelo, servidor);
            return View("Snapshot", modelo);
        }

        // Comprobar que el nombre del snapshot no exista.
        using (var validarNombre = new SqlCommand(
            "SELECT DB_ID(@nombre);", conexion))
        {
            validarNombre.Parameters.AddWithValue(
                "@nombre", modelo.NombreSnapshot);

            var resultado = await validarNombre.ExecuteScalarAsync();

            if (resultado != null && resultado != DBNull.Value)
            {
                ModelState.AddModelError(
                    nameof(modelo.NombreSnapshot),
                    "Ya existe una base de datos o snapshot con ese nombre.");

                await CargarDatosSnapshot(modelo, servidor);
                return View("Snapshot", modelo);
            }
        }

        // Obtener todos los archivos de datos de la base original.
        var archivosDatos = new List<(string NombreLogico, string RutaFisica)>();

        using (var comandoArchivos = new SqlCommand(
            @"SELECT
                name,
                physical_name
              FROM sys.master_files
              WHERE database_id = DB_ID(@nombre)
                AND type = 0
              ORDER BY file_id;",
            conexion))
        {
            comandoArchivos.Parameters.AddWithValue(
                "@nombre", modelo.NombreBaseDatos);

            using var lector = await comandoArchivos.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                archivosDatos.Add((
                    lector["name"].ToString()!,
                    lector["physical_name"].ToString()!
                ));
            }
        }

        if (archivosDatos.Count == 0)
        {
            throw new InvalidOperationException(
                "No se encontraron archivos de datos para crear el snapshot.");
        }

        // Construir una entrada ON por cada archivo de datos.
        var archivosSnapshot = new List<string>();

        string identificador = Guid.NewGuid().ToString("N");

        for (int i = 0; i < archivosDatos.Count; i++)
        {
            var archivo = archivosDatos[i];

            string? carpeta = Path.GetDirectoryName(
                archivo.RutaFisica);

            if (string.IsNullOrWhiteSpace(carpeta))
            {
                throw new InvalidOperationException(
                    "No se pudo determinar la carpeta del archivo de datos.");
            }

            string nombreArchivo =
                $"{modelo.NombreSnapshot}_{identificador}_{i + 1}.ss";

            string rutaSnapshot = Path.Combine(
                carpeta,
                nombreArchivo);

            string nombreLogicoSeguro =
                archivo.NombreLogico.Replace("'", "''");

            string rutaSegura =
                rutaSnapshot.Replace("'", "''");

            archivosSnapshot.Add(
                $"(NAME = N'{nombreLogicoSeguro}', FILENAME = N'{rutaSegura}')");
        }

        string origenSeguro =
            $"[{modelo.NombreBaseDatos.Replace("]", "]]")}]";

        string snapshotSeguro =
            $"[{modelo.NombreSnapshot.Replace("]", "]]")}]";

        string sentencia =
            $@"CREATE DATABASE {snapshotSeguro}
               ON {string.Join(",\n", archivosSnapshot)}
               AS SNAPSHOT OF {origenSeguro};";

        using (var crear = new SqlCommand(sentencia, conexion))
        {
            crear.CommandTimeout = 0;
            await crear.ExecuteNonQueryAsync();
        }

        // Verificar que el snapshot quedó disponible.
        using (var verificar = new SqlCommand(
            @"SELECT state_desc
              FROM sys.databases
              WHERE name = @nombre
                AND source_database_id IS NOT NULL;",
            conexion))
        {
            verificar.Parameters.AddWithValue(
                "@nombre", modelo.NombreSnapshot);

            var estado = await verificar.ExecuteScalarAsync();

            if (estado?.ToString() != "ONLINE")
            {
                throw new InvalidOperationException(
                    "El snapshot fue creado, pero no quedó ONLINE.");
            }
        }

        modelo.OperacionExitosa = true;
        modelo.Mensaje =
            $"El snapshot '{modelo.NombreSnapshot}' se creó correctamente.";

        _logger.LogInformation(
            "Se creó el snapshot {Snapshot} de la base {BaseDatos} en la instancia {Id}.",
            modelo.NombreSnapshot,
            modelo.NombreBaseDatos,
            modelo.IdInstancia);

        ModelState.Clear();
        modelo.NombreSnapshot = string.Empty;

        await CargarDatosSnapshot(modelo, servidor);
        return View("Snapshot", modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al crear el snapshot de la base {BaseDatos}.",
            modelo.NombreBaseDatos);

        modelo.OperacionExitosa = false;
        modelo.Mensaje =
            "No fue posible crear el snapshot: " + ex.Message;

        await CargarDatosSnapshot(modelo, servidor);
        return View("Snapshot", modelo);
    }
}


[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> EliminarSnapshot(
    int idInstancia,
    string nombreSnapshot)
{
            if (!await PuedeAdministrarInstanciaAsync(idInstancia))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    try
    {
        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        // Solo se permite eliminar bases que sean snapshots.
        using (var validar = new SqlCommand(
            @"SELECT COUNT(*)
              FROM sys.databases
              WHERE name = @nombre
                AND source_database_id IS NOT NULL;",
            conexion))
        {
            validar.Parameters.AddWithValue(
                "@nombre", nombreSnapshot);

            int esSnapshot = Convert.ToInt32(
                await validar.ExecuteScalarAsync());

            if (esSnapshot == 0)
            {
                return BadRequest(
                    "La base indicada no es un snapshot. No se puede eliminar desde esta sección.");
            }
        }

        string nombreSeguro =
            $"[{nombreSnapshot.Replace("]", "]]")}]";

        using (var eliminar = new SqlCommand(
            $"DROP DATABASE {nombreSeguro};",
            conexion))
        {
            await eliminar.ExecuteNonQueryAsync();
        }

        TempData["MensajeSnapshot"] =
            $"El snapshot '{nombreSnapshot}' se eliminó correctamente.";

        _logger.LogInformation(
            "Se eliminó el snapshot {Snapshot} de la instancia {Id}.",
            nombreSnapshot,
            idInstancia);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al eliminar el snapshot {Snapshot}.",
            nombreSnapshot);

        TempData["ErrorSnapshot"] =
            "No fue posible eliminar el snapshot: " + ex.Message;
    }

    return RedirectToAction(
        nameof(Snapshot),
        new { id = idInstancia });
}


private async Task CargarDatosSnapshot(
    SnapshotBaseDatosViewModel modelo,
    InstanciaServidor servidor)
{
    using var conexion = CrearConexionServidor(servidor);
    await conexion.OpenAsync();

    modelo.BasesDatosDisponibles.Clear();
    modelo.Snapshots.Clear();

    // Cargar bases de datos de usuario que no sean snapshots.
    using (var comandoBases = new SqlCommand(
        @"SELECT name
          FROM sys.databases
          WHERE database_id > 4
            AND source_database_id IS NULL
            AND state_desc = 'ONLINE'
          ORDER BY name;",
        conexion))
    using (var lectorBases = await comandoBases.ExecuteReaderAsync())
    {
        while (await lectorBases.ReadAsync())
        {
            modelo.BasesDatosDisponibles.Add(
                lectorBases["name"].ToString()!);
        }
    }

    // Cargar snapshots existentes.
    using (var comandoSnapshots = new SqlCommand(
        @"SELECT
            s.name AS NombreSnapshot,
            b.name AS NombreBaseOriginal,
            s.create_date AS FechaCreacion,
            s.state_desc AS Estado
          FROM sys.databases s
          INNER JOIN sys.databases b
            ON s.source_database_id = b.database_id
          WHERE s.source_database_id IS NOT NULL
          ORDER BY s.create_date DESC;",
        conexion))
    using (var lectorSnapshots =
        await comandoSnapshots.ExecuteReaderAsync())
    {
        while (await lectorSnapshots.ReadAsync())
        {
            modelo.Snapshots.Add(new SnapshotRegistradoViewModel
            {
                NombreSnapshot =
                    lectorSnapshots["NombreSnapshot"].ToString()!,

                NombreBaseOriginal =
                    lectorSnapshots["NombreBaseOriginal"].ToString()!,

                FechaCreacion =
                    Convert.ToDateTime(lectorSnapshots["FechaCreacion"]),

                Estado =
                    lectorSnapshots["Estado"].ToString()!
            });
        }
    }
}


// Comprueba rutas desde el contexto del servicio de SQL Server.
// Esto evita depender de los permisos NTFS del proceso ASP.NET Core.
private async Task<(bool ExisteArchivo, bool EsDirectorio, bool ExisteDirectorioPadre)>
    ConsultarExistenciaRutaEnSqlAsync(SqlConnection conexion, string ruta)
{
    using var comando = new SqlCommand(
        "EXEC master.dbo.xp_fileexist @ruta;",
        conexion);

    comando.Parameters.AddWithValue("@ruta", ruta);

    using var lector = await comando.ExecuteReaderAsync();

    if (!await lector.ReadAsync())
        return (false, false, false);

    return (
        Convert.ToInt32(lector[0]) == 1,
        Convert.ToInt32(lector[1]) == 1,
        Convert.ToInt32(lector[2]) == 1
    );
}

[HttpGet]
public async Task<IActionResult> MoverArchivos(
    int id,
    string? nombreBaseDatos)
{
    // Solo administradores o usuarios con permiso de administración.
    if (!await PuedeAdministrarInstanciaAsync(id))
        return Forbid();

    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == id);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    var modelo = new MoverArchivosViewModel
    {
        IdInstancia = id,
        AliasServidor = servidor.Alias,
CarpetaDestino = @"C:\SQLData_Nuevo"    };

    try
    {
        // Recuperar operaciones que todavía necesitan atención.
        var movimientosPendientes = await _context.MovimientosArchivosPendientes
            .AsNoTracking()
            .Where(m =>
                m.IdInstancia == id &&
                (m.Estado == "Pendiente" ||
                 m.Estado == "Preparando" ||
                 m.Estado == "Preparado" ||
                 m.Estado == "Error"))
            .OrderByDescending(m => m.FechaRegistro)
            .ToListAsync();

        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        // Consultar bases de usuario ONLINE.
        using (var comandoBases = new SqlCommand(
            @"SELECT name
              FROM sys.databases
              WHERE database_id > 4
                AND source_database_id IS NULL
                AND state_desc = 'ONLINE'
              ORDER BY name;",
            conexion))
        using (var lectorBases = await comandoBases.ExecuteReaderAsync())
        {
            while (await lectorBases.ReadAsync())
            {
                modelo.BasesDatosDisponibles.Add(
                    lectorBases["name"].ToString()!);
            }
        }

        // Incluir también bases con movimientos pendientes,
        // aunque estén OFFLINE.
        foreach (var movimiento in movimientosPendientes)
        {
            if (!modelo.BasesDatosDisponibles.Contains(
                movimiento.NombreBaseDatos))
            {
                modelo.BasesDatosDisponibles.Add(
                    movimiento.NombreBaseDatos);
            }
        }

        modelo.BasesDatosDisponibles =
            modelo.BasesDatosDisponibles
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList();

        if (!string.IsNullOrWhiteSpace(nombreBaseDatos))
        {
            modelo.NombreBaseDatos = nombreBaseDatos;

            var registrosBase = movimientosPendientes
                .Where(m => m.NombreBaseDatos == nombreBaseDatos)
                .ToList();

            var registroPreparado = registrosBase
                .Where(m => m.Estado == "Preparado")
                .GroupBy(m => m.IdMovimiento)
                .OrderByDescending(g => g.Max(x => x.FechaRegistro))
                .FirstOrDefault();

            if (registroPreparado != null)
            {
                // Recuperar las rutas desde el registro persistente.
                foreach (var registro in registroPreparado)
                {
                    modelo.Archivos.Add(new ArchivoMoverViewModel
                    {
                        NombreLogico = registro.NombreLogico,
                        TipoArchivo = registro.TipoArchivo,
                        RutaActual = registro.RutaOriginal,
                        NuevaRuta = registro.RutaNueva
                    });
                }

                modelo.OperacionPreparada = true;
                modelo.OperacionExitosa = true;
                modelo.Mensaje =
                    "Se recuperó un movimiento preparado. La operación continúa pendiente de trasladar físicamente los archivos.";
            }
            else if (registrosBase.Any())
            {
                var ultimoGrupo = registrosBase
                    .GroupBy(m => m.IdMovimiento)
                    .OrderByDescending(g => g.Max(x => x.FechaRegistro))
                    .First();

                foreach (var registro in ultimoGrupo)
                {
                    modelo.Archivos.Add(new ArchivoMoverViewModel
                    {
                        NombreLogico = registro.NombreLogico,
                        TipoArchivo = registro.TipoArchivo,
                        RutaActual = registro.RutaOriginal,
                        NuevaRuta = registro.RutaNueva
                    });
                }

                modelo.OperacionPreparada = false;
                modelo.OperacionExitosa = false;
                modelo.Mensaje =
                    "Esta base tiene un movimiento incompleto (" +
                    string.Join(", ", ultimoGrupo.Select(x => x.Estado).Distinct()) +
                    "). Usa la opción de recuperación para devolverla a sus rutas originales. No inicies otro movimiento.";
            }
            else if (modelo.BasesDatosDisponibles.Contains(nombreBaseDatos))
            {
                // Consultar archivos actuales si no hay movimiento pendiente.
                using var comandoArchivos = new SqlCommand(
                    @"SELECT
                        mf.name AS NombreLogico,
                        mf.type_desc AS TipoArchivo,
                        mf.physical_name AS RutaActual
                      FROM sys.master_files mf
                      INNER JOIN sys.databases d
                        ON mf.database_id = d.database_id
                      WHERE d.name = @nombre
                        AND d.database_id > 4
                        AND d.source_database_id IS NULL
                      ORDER BY mf.file_id;",
                    conexion);

                comandoArchivos.Parameters.AddWithValue(
                    "@nombre", nombreBaseDatos);

                using var lectorArchivos =
                    await comandoArchivos.ExecuteReaderAsync();

                while (await lectorArchivos.ReadAsync())
                {
                    string rutaActual =
                        lectorArchivos["RutaActual"].ToString()!;

                    modelo.Archivos.Add(new ArchivoMoverViewModel
                    {
                        NombreLogico =
                            lectorArchivos["NombreLogico"].ToString()!,

                        TipoArchivo =
                            lectorArchivos["TipoArchivo"].ToString()!,

                        RutaActual = rutaActual,

                        NuevaRuta = Path.Combine(
                            modelo.CarpetaDestino,
                            Path.GetFileName(rutaActual))
                    });
                }
            }
        }

        return View(modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al consultar los archivos de la instancia {Id}.", id);

        return Content(
            "No fue posible consultar los archivos. " + ex.Message);
    }
}



[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> PrepararMovimiento(
    int idInstancia,
    string nombreBaseDatos)
{
            if (!await PuedeAdministrarInstanciaAsync(idInstancia))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    string nombreServidor = servidor.Servidor.Trim();

    bool esLocal =
        nombreServidor.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals(".", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

    if (!esLocal)
        return BadRequest("El movimiento está habilitado solamente para la instancia local.");

const string carpetaDestino = @"C:\SQLData_Nuevo";
    var modelo = new MoverArchivosViewModel
    {
        IdInstancia = idInstancia,
        AliasServidor = servidor.Alias,
        NombreBaseDatos = nombreBaseDatos,
        CarpetaDestino = carpetaDestino
    };

    Guid idMovimiento = Guid.NewGuid();

    var registros = new List<MovimientoArchivoPendiente>();
    var archivosModificados = new List<MovimientoArchivoPendiente>();

    try
    {
        // Evitar que exista otro movimiento sin resolver.
        var movimientosActivos = await _context.MovimientosArchivosPendientes
            .AsNoTracking()
            .Where(m =>
                m.IdInstancia == idInstancia &&
                m.NombreBaseDatos == nombreBaseDatos &&
                (m.Estado == "Pendiente" ||
                 m.Estado == "Preparando" ||
                 m.Estado == "Preparado" ||
                 m.Estado == "Error"))
            .AnyAsync();

        if (movimientosActivos)
            throw new InvalidOperationException(
                "Esta base de datos ya tiene un movimiento pendiente o requiere recuperación.");

        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        var carpetaDestinoSql = await ConsultarExistenciaRutaEnSqlAsync(
            conexion, carpetaDestino);

        if (!carpetaDestinoSql.EsDirectorio)
    throw new DirectoryNotFoundException(
        $"SQL Server no encuentra la carpeta {carpetaDestino} o no puede acceder a ella.");

        // Validar que sea una base de usuario y esté ONLINE.
        using (var validar = new SqlCommand(
            @"SELECT COUNT(*)
              FROM sys.databases
              WHERE name = @nombre
                AND database_id > 4
                AND source_database_id IS NULL
                AND state_desc = 'ONLINE';",
            conexion))
        {
            validar.Parameters.AddWithValue("@nombre", nombreBaseDatos);

            int existe = Convert.ToInt32(
                await validar.ExecuteScalarAsync());

            if (existe == 0)
                throw new InvalidOperationException(
                    "La base no existe, no está ONLINE o es un snapshot.");
        }

        // Consultar primero los metadatos y cerrar el lector antes de
        // ejecutar xp_fileexist en la misma conexión.
        var archivosFisicos = new List<(string NombreLogico, string Tipo, string Ruta)>();

        using (var comando = new SqlCommand(
            @"SELECT name, type_desc, physical_name
              FROM sys.master_files
              WHERE database_id = DB_ID(@nombre)
              ORDER BY file_id;",
            conexion))
        {
            comando.Parameters.AddWithValue("@nombre", nombreBaseDatos);

            using var lector = await comando.ExecuteReaderAsync();

            while (await lector.ReadAsync())
            {
                archivosFisicos.Add((
                    lector["name"].ToString()!,
                    lector["type_desc"].ToString()!,
                    lector["physical_name"].ToString()!
                ));
            }
        }

        foreach (var archivo in archivosFisicos)
        {
            string tipo = archivo.Tipo;
            string rutaActual = archivo.Ruta;
            string nombreLogico = archivo.NombreLogico;

            if (tipo != "ROWS" && tipo != "LOG")
                throw new InvalidOperationException(
                    $"El archivo de tipo {tipo} requiere un procedimiento especial.");

            var originalSql = await ConsultarExistenciaRutaEnSqlAsync(
                conexion, rutaActual);

            if (!originalSql.ExisteArchivo)
                throw new FileNotFoundException(
                    "SQL Server no encontró el archivo original.", rutaActual);

            string nuevaRuta = Path.Combine(
                carpetaDestino,
                Path.GetFileName(rutaActual));

            var destinoSql = await ConsultarExistenciaRutaEnSqlAsync(
                conexion, nuevaRuta);

            if (destinoSql.ExisteArchivo)
                throw new InvalidOperationException(
                    $"Ya existe un archivo en la ruta de destino: {nuevaRuta}");

            registros.Add(new MovimientoArchivoPendiente
            {
                IdMovimiento = idMovimiento,
                IdInstancia = idInstancia,
                NombreBaseDatos = nombreBaseDatos,
                NombreLogico = nombreLogico,
                TipoArchivo = tipo,
                RutaOriginal = rutaActual,
                RutaNueva = nuevaRuta,
                Estado = "Pendiente",
                FechaRegistro = DateTime.Now
            });

            modelo.Archivos.Add(new ArchivoMoverViewModel
            {
                NombreLogico = nombreLogico,
                TipoArchivo = tipo,
                RutaActual = rutaActual,
                NuevaRuta = nuevaRuta
            });
        }

        if (!registros.Any())
            throw new InvalidOperationException(
                "No se encontraron archivos para mover.");

        // Guardar las rutas originales antes de modificar SQL Server.
        _context.MovimientosArchivosPendientes.AddRange(registros);
        await _context.SaveChangesAsync();

        // Cambiar el estado del movimiento.
        foreach (var registro in registros)
            registro.Estado = "Preparando";

        await _context.SaveChangesAsync();

        string nombreSeguro =
            $"[{nombreBaseDatos.Replace("]", "]]")}]";

        // Registrar las nuevas rutas en SQL Server.
        foreach (var registro in registros)
        {
            string logicoSeguro =
                registro.NombreLogico.Replace("'", "''");

            string rutaSegura =
                registro.RutaNueva.Replace("'", "''");

            using var modificar = new SqlCommand(
                $@"ALTER DATABASE {nombreSeguro}
                   MODIFY FILE
                   (
                       NAME = N'{logicoSeguro}',
                       FILENAME = N'{rutaSegura}'
                   );",
                conexion);

            await modificar.ExecuteNonQueryAsync();

            archivosModificados.Add(registro);
        }

        // Desconectar usuarios y poner la base fuera de línea.
        using (var desconectar = new SqlCommand(
            $@"ALTER DATABASE {nombreSeguro}
               SET OFFLINE WITH ROLLBACK IMMEDIATE;",
            conexion))
        {
            desconectar.CommandTimeout = 60;
            await desconectar.ExecuteNonQueryAsync();
        }

        // Registrar que el movimiento está preparado.
        foreach (var registro in registros)
            registro.Estado = "Preparado";

        await _context.SaveChangesAsync();

        modelo.OperacionExitosa = true;
        modelo.OperacionPreparada = true;
        modelo.Mensaje =
            "La base está fuera de línea. Las rutas originales y nuevas quedaron registradas. Ahora puedes mover físicamente los archivos.";

        return View("MoverArchivos", modelo);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al preparar el movimiento de archivos de {BaseDatos}.",
            nombreBaseDatos);

        bool recuperacionCorrecta = false;

        // Intentar recuperar las rutas originales.
        if (archivosModificados.Any())
        {
            try
            {
                using var conexionReversion = CrearConexionServidor(servidor);
                await conexionReversion.OpenAsync();

                string nombreSeguro =
                    $"[{nombreBaseDatos.Replace("]", "]]")}]";

                foreach (var registro in archivosModificados)
                {
                    string logicoSeguro =
                        registro.NombreLogico.Replace("'", "''");

                    string rutaSegura =
                        registro.RutaOriginal.Replace("'", "''");

                    using var revertir = new SqlCommand(
                        $@"ALTER DATABASE {nombreSeguro}
                           MODIFY FILE
                           (
                               NAME = N'{logicoSeguro}',
                               FILENAME = N'{rutaSegura}'
                           );",
                        conexionReversion);

                    await revertir.ExecuteNonQueryAsync();
                }

                // Intentar dejar nuevamente ONLINE la base.
                using var activar = new SqlCommand(
                    $"ALTER DATABASE {nombreSeguro} SET ONLINE;",
                    conexionReversion);

                await activar.ExecuteNonQueryAsync();

                recuperacionCorrecta = true;
            }
            catch (Exception errorReversion)
            {
                _logger.LogError(errorReversion,
                    "No fue posible recuperar completamente la base {BaseDatos}.",
                    nombreBaseDatos);
            }
        }
        else
        {
            recuperacionCorrecta = true;
        }

        // Registrar el resultado de la recuperación.
        foreach (var registro in registros)
        {
            registro.Estado = recuperacionCorrecta
                ? "Cancelado"
                : "Error";
        }

        if (registros.Any())
        {
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (Exception errorRegistro)
            {
                _logger.LogError(errorRegistro,
                    "No fue posible actualizar el registro del movimiento {IdMovimiento}.",
                    idMovimiento);
            }
        }

        return Content(
            recuperacionCorrecta
                ? "No fue posible preparar el movimiento. Se intentó recuperar la base de datos. Detalle: " + ex.Message
                : "ATENCIÓN: No fue posible recuperar automáticamente la base de datos. No muevas ni elimines los archivos. Detalle: " + ex.Message);
    }
}


[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> CompletarMovimiento(
    int idInstancia,
    string nombreBaseDatos)
{
            if (!await PuedeAdministrarInstanciaAsync(idInstancia))
                return Forbid();


    var servidor = await _context.InstanciasServidor
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia);

    if (servidor == null)
        return NotFound("No se encontró la instancia.");

    if (!servidor.Activa)
        return BadRequest("La instancia está desactivada.");

    string nombreServidor = servidor.Servidor.Trim();

    bool esLocal =
        nombreServidor.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals(".", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
        nombreServidor.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

    if (!esLocal)
        return BadRequest("El movimiento está habilitado solamente para la instancia local.");

const string carpetaDestino = @"C:\SQLData_Nuevo";
    try
    {
        // Recuperar los registros del movimiento preparado.
        var registros = await _context.MovimientosArchivosPendientes
            .Where(m =>
                m.IdInstancia == idInstancia &&
                m.NombreBaseDatos == nombreBaseDatos &&
                m.Estado == "Preparado")
            .ToListAsync();

        if (!registros.Any())
            return BadRequest(
                "No existe un movimiento preparado para esta base de datos.");

        var identificadores = registros
            .Select(m => m.IdMovimiento)
            .Distinct()
            .ToList();

        if (identificadores.Count != 1)
            return BadRequest(
                "Se encontraron varios movimientos preparados. Se requiere revisión.");

        using var conexion = CrearConexionServidor(servidor);
        await conexion.OpenAsync();

        // Confirmar el estado actual de la base.
        string? estadoActual;

        using (var validar = new SqlCommand(
            @"SELECT state_desc
              FROM sys.databases
              WHERE name = @nombre
                AND database_id > 4
                AND source_database_id IS NULL;",
            conexion))
        {
            validar.Parameters.AddWithValue("@nombre", nombreBaseDatos);

            estadoActual =
                (await validar.ExecuteScalarAsync())?.ToString();
        }

        if (estadoActual != "OFFLINE" && estadoActual != "ONLINE")
            throw new InvalidOperationException(
                "La base no existe o tiene un estado que no permite completar el movimiento.");

        // Verificar todas las rutas y los archivos físicos.
        foreach (var registro in registros)
        {
            string rutaCompleta = Path.GetFullPath(registro.RutaNueva);

            string carpetaCompleta = Path.GetFullPath(carpetaDestino)
                .TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!rutaCompleta.StartsWith(
                carpetaCompleta,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"La ruta no corresponde a {carpetaDestino}: {registro.RutaNueva}");
            }

            var archivoDestinoSql = await ConsultarExistenciaRutaEnSqlAsync(
                conexion, rutaCompleta);

            if (!archivoDestinoSql.ExisteArchivo)
            {
                throw new FileNotFoundException(
                    "SQL Server no encontró un archivo en su nueva ubicación.",
                    rutaCompleta);
            }
        }

        // Activar la base solamente si todavía está OFFLINE.
        string nombreSeguro =
            $"[{nombreBaseDatos.Replace("]", "]]")}]";

        if (estadoActual == "OFFLINE")
        {
            using var activar = new SqlCommand(
                $"ALTER DATABASE {nombreSeguro} SET ONLINE;",
                conexion);

            activar.CommandTimeout = 60;
            await activar.ExecuteNonQueryAsync();
        }

        // Confirmar que quedó ONLINE.
        using (var verificar = new SqlCommand(
            @"SELECT state_desc
              FROM sys.databases
              WHERE name = @nombre;",
            conexion))
        {
            verificar.Parameters.AddWithValue("@nombre", nombreBaseDatos);

            string? estado =
                (await verificar.ExecuteScalarAsync())?.ToString();

            if (estado != "ONLINE")
                throw new InvalidOperationException(
                    "La base de datos no quedó ONLINE.");
        }

        // Registrar la finalización.
        foreach (var registro in registros)
        {
            registro.Estado = "Completado";
            registro.FechaFinalizacion = DateTime.Now;
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Se completó el movimiento {Movimiento} de {BaseDatos} en la instancia {Id}.",
            identificadores[0],
            nombreBaseDatos,
            idInstancia);

        TempData["MensajeMovimiento"] =
            $"Los archivos de '{nombreBaseDatos}' se movieron correctamente y la base está ONLINE.";

        return RedirectToAction(
            nameof(MoverArchivos),
            new
            {
                id = idInstancia,
                nombreBaseDatos
            });
    }
    catch (Exception ex)
    {
        _logger.LogError(ex,
            "Error al completar el movimiento de archivos de {BaseDatos}.",
            nombreBaseDatos);

        return Content(
            "No fue posible completar el movimiento. " + ex.Message +
            " El registro se conserva para permitir una revisión o un nuevo intento. No elimines ni renombres los archivos.");
    }
}



    // Recuperación explícita: devuelve la base a sus rutas originales.
    // Solo continúa si TODOS los archivos originales existen.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecuperarMovimiento(
        int idInstancia,
        string nombreBaseDatos)
    {
            if (!await PuedeAdministrarInstanciaAsync(idInstancia))
                return Forbid();


        var servidor = await _context.InstanciasServidor
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia);

        if (servidor == null)
            return NotFound("No se encontró la instancia.");

        if (!servidor.Activa)
            return BadRequest("La instancia está desactivada.");

        string nombreServidor = servidor.Servidor.Trim();
        bool esLocal =
            nombreServidor.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            nombreServidor.Equals(".", StringComparison.OrdinalIgnoreCase) ||
            nombreServidor.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
            nombreServidor.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
            nombreServidor.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

        if (!esLocal)
            return BadRequest("La recuperación está habilitada solamente para la instancia local.");

        try
        {
            var registros = await _context.MovimientosArchivosPendientes
                .Where(m =>
                    m.IdInstancia == idInstancia &&
                    m.NombreBaseDatos == nombreBaseDatos &&
                    (m.Estado == "Pendiente" ||
                     m.Estado == "Preparando" ||
                     m.Estado == "Preparado" ||
                     m.Estado == "Error"))
                .OrderByDescending(m => m.FechaRegistro)
                .ToListAsync();

            if (!registros.Any())
                return BadRequest("No hay movimientos pendientes que requieran recuperación.");

            var grupos = registros.GroupBy(m => m.IdMovimiento).ToList();
            if (grupos.Count != 1)
                return BadRequest("Hay más de un movimiento pendiente para esta base. Se requiere revisión manual.");

            var movimiento = grupos[0].ToList();
            if (movimiento.Select(m => m.NombreLogico).Distinct(StringComparer.OrdinalIgnoreCase).Count() != movimiento.Count)
                return BadRequest("El registro contiene archivos lógicos duplicados. No se modificó la base.");

            using var conexion = CrearConexionServidor(servidor);
            await conexion.OpenAsync();

            // No se inicia una recuperación si SQL Server no encuentra
            // cualquiera de los archivos originales.
            foreach (var registro in movimiento)
            {
                var originalSql = await ConsultarExistenciaRutaEnSqlAsync(
                    conexion, registro.RutaOriginal);

                if (!originalSql.ExisteArchivo)
                    return BadRequest(
                        $"SQL Server no encontró el archivo original: {registro.RutaOriginal}. " +
                        "No muevas ni elimines archivos; la base no se modificó.");
            }

            string? estado;
            using (var consultarEstado = new SqlCommand(
                @"SELECT state_desc
                  FROM sys.databases
                  WHERE name = @nombre
                    AND database_id > 4
                    AND source_database_id IS NULL;", conexion))
            {
                consultarEstado.Parameters.AddWithValue("@nombre", nombreBaseDatos);
                estado = (await consultarEstado.ExecuteScalarAsync())?.ToString();
            }

            if (estado != "ONLINE" && estado != "OFFLINE")
                throw new InvalidOperationException(
                    "La base no existe o su estado no permite una recuperación segura.");

            string nombreSeguro = $"[{nombreBaseDatos.Replace("]", "]]" )}]";

            // Si está ONLINE, se desconecta antes de cambiar las rutas.
            if (estado == "ONLINE")
            {
                using var desconectar = new SqlCommand(
                    $@"ALTER DATABASE {nombreSeguro}
                       SET OFFLINE WITH ROLLBACK IMMEDIATE;", conexion);
                desconectar.CommandTimeout = 60;
                await desconectar.ExecuteNonQueryAsync();
            }

            // Restaurar en SQL Server las rutas originales registradas.
            foreach (var registro in movimiento)
            {
                string logicoSeguro = registro.NombreLogico.Replace("'", "''");
                string rutaSegura = registro.RutaOriginal.Replace("'", "''");

                using var restaurarRuta = new SqlCommand(
                    $@"ALTER DATABASE {nombreSeguro}
                       MODIFY FILE
                       (
                           NAME = N'{logicoSeguro}',
                           FILENAME = N'{rutaSegura}'
                       );", conexion);
                await restaurarRuta.ExecuteNonQueryAsync();
            }

            using (var activar = new SqlCommand(
                $"ALTER DATABASE {nombreSeguro} SET ONLINE;", conexion))
            {
                activar.CommandTimeout = 60;
                await activar.ExecuteNonQueryAsync();
            }

            // Verificar estado y rutas efectivas antes de cerrar el movimiento.
            using (var verificar = new SqlCommand(
                @"SELECT mf.name, mf.physical_name, d.state_desc
                  FROM sys.master_files mf
                  INNER JOIN sys.databases d ON d.database_id = mf.database_id
                  WHERE d.name = @nombre
                  ORDER BY mf.file_id;", conexion))
            {
                verificar.Parameters.AddWithValue("@nombre", nombreBaseDatos);
                var rutasVerificadas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string? estadoVerificado = null;

                using var lector = await verificar.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    rutasVerificadas[lector["name"].ToString()!] = lector["physical_name"].ToString()!;
                    estadoVerificado = lector["state_desc"].ToString();
                }

                if (estadoVerificado != "ONLINE")
                    throw new InvalidOperationException("La base no quedó ONLINE después de restaurar las rutas.");

                foreach (var registro in movimiento)
                {
                    if (!rutasVerificadas.TryGetValue(registro.NombreLogico, out var ruta) ||
                        !string.Equals(Path.GetFullPath(ruta), Path.GetFullPath(registro.RutaOriginal), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"No se pudo confirmar la ruta original del archivo {registro.NombreLogico}.");
                    }
                }
            }

            foreach (var registro in movimiento)
            {
                registro.Estado = "Cancelado";
                registro.FechaFinalizacion = DateTime.Now;
            }
            await _context.SaveChangesAsync();

            _logger.LogWarning(
                "Se recuperó la base {BaseDatos} devolviéndola a sus rutas originales. Movimiento {Movimiento}.",
                nombreBaseDatos, movimiento[0].IdMovimiento);

            TempData["MensajeMovimiento"] =
                $"La base '{nombreBaseDatos}' se recuperó usando sus rutas originales y quedó ONLINE. Los archivos de destino no se eliminaron.";

            return RedirectToAction(nameof(MoverArchivos), new { id = idInstancia, nombreBaseDatos });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error al recuperar el movimiento de archivos de {BaseDatos}.", nombreBaseDatos);

            return Content(
                "No fue posible completar la recuperación: " + ex.Message +
                " No elimines, renombres ni muevas ningún archivo. La operación requiere revisión.");
        }
    }


    }
}
