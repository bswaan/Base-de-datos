
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.Models.ViewModels;

namespace MAJ_DB.Services
{
    public class RespaldoService
    {
        private readonly MAJDBContext _context;
        private readonly IDataProtector _protector;

        private static readonly Regex NombreSqlValido =
            new(@"^[a-zA-Z0-9_\-\.]+$", RegexOptions.Compiled);

        public RespaldoService(
            MAJDBContext context,
            IDataProtectionProvider dataProtectionProvider)
        {
            _context = context;
            _protector = dataProtectionProvider.CreateProtector(
                "MAJ_DB.CredencialesServidor.v1");
        }

        // =========================================================
        // CONEXIÓN CON SQL SERVER
        // =========================================================

        private SqlConnection CrearConexion(InstanciaServidor servidor)
        {
            string servidorIngresado = servidor.Servidor.Trim();

            bool esLocalDB = servidorIngresado.StartsWith(
                "(localdb)\\",
                StringComparison.OrdinalIgnoreCase);

            var builder = new SqlConnectionStringBuilder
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
                builder.IntegratedSecurity = true;
            }
            else if (servidor.TipoAutenticacion == "SQL")
            {
                if (string.IsNullOrWhiteSpace(servidor.PasswordCifrado))
                    throw new InvalidOperationException(
                        "La instancia no tiene contraseña registrada.");

                builder.UserID = servidor.UsuarioConexion;
                builder.Password = _protector.Unprotect(
                    servidor.PasswordCifrado);
            }
            else
            {
                throw new InvalidOperationException(
                    "Tipo de autenticación de instancia no válido.");
            }

            return new SqlConnection(builder.ConnectionString);
        }

        private static string NombreSeguroSql(string nombre)
        {
            return $"[{nombre.Replace("]", "]]")}]";
        }

        private static string TextoSqlSeguro(string valor)
        {
            return valor.Replace("'", "''");
        }

        // =========================================================
        // CONSULTAR BASES DE DATOS
        // =========================================================

        public async Task<List<BaseDatosOpcionViewModel>>
            ObtenerBasesDeDatosAsync(int idInstancia)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.IdInstancia == idInstancia && s.Activa);

            if (servidor == null)
                return new List<BaseDatosOpcionViewModel>();

            var lista = new List<BaseDatosOpcionViewModel>();

            using var conexion = CrearConexion(servidor);
            await conexion.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT name, recovery_model_desc, state_desc
                FROM sys.databases
                WHERE database_id > 4
                  AND state_desc = 'ONLINE'
                  AND source_database_id IS NULL
                ORDER BY name;", conexion);

            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                lista.Add(new BaseDatosOpcionViewModel
                {
                    Nombre = reader["name"].ToString()!,
                    ModeloRecuperacion =
                        reader["recovery_model_desc"].ToString()!,
                    Estado = reader["state_desc"].ToString()!
                });
            }

            return lista;
        }

        // =========================================================
        // EJECUTAR RESPALDO
        // =========================================================

        public async Task<(bool Exito, string Mensaje)> EjecutarRespaldoAsync(
            NuevoRespaldoInputModel input,
            string usuarioSolicitante)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.IdInstancia == input.IdInstancia && s.Activa);

            if (servidor == null)
                return (false,
                    "La instancia seleccionada no existe o está desactivada.");

            if (string.IsNullOrWhiteSpace(input.BaseDatos) ||
                !NombreSqlValido.IsMatch(input.BaseDatos.Trim()))
            {
                return (false,
                    "El nombre de la base de datos no es válido.");
            }

            if (input.TipoRespaldo is not ("Completo" or "Diferencial" or "Log"))
                return (false, "El tipo de respaldo seleccionado no es válido.");

            if (input.TipoDestino is not ("Local" or "Remoto"))
                return (false, "El destino seleccionado no es válido.");

            var opcionesTexto = new List<string>();

            if (input.UsarCompresion)
                opcionesTexto.Add("Compresión");

            if (input.TruncarLog)
                opcionesTexto.Add("Respaldo de log");

            if (input.CopyOnly)
                opcionesTexto.Add("Copy Only");

            if (input.UsarCifrado)
                opcionesTexto.Add("Cifrado AES-256");

            var registro = new OperacionRespaldo
            {
                IdInstancia = servidor.IdInstancia,
                AliasInstancia = servidor.Alias,
                BaseDatos = input.BaseDatos.Trim(),
                TipoOperacion = "Respaldo",
                TipoRespaldo = input.TipoRespaldo,
                TipoDestino = input.TipoDestino,
                OpcionesAplicadas = opcionesTexto.Any()
                    ? string.Join(", ", opcionesTexto)
                    : "Estándar",
                RutaArchivo = input.RutaPersonalizada?.Trim()
                    ?? "(Ruta predeterminada del servidor)",
                Estado = "En ejecucion",
                UsuarioSolicitante = usuarioSolicitante,
                FechaInicio = DateTime.Now
            };

            _context.OperacionesRespaldo.Add(registro);
            await _context.SaveChangesAsync();

            try
            {
                using var conexion = CrearConexion(servidor);
                await conexion.OpenAsync();

                // 1. Comprobar existencia y modelo de recuperación.

                string modeloRecuperacion;

                using (var cmdInfo = new SqlCommand(@"
                    SELECT recovery_model_desc
                    FROM sys.databases
                    WHERE name = @bd
                      AND database_id > 4
                      AND state_desc = 'ONLINE';", conexion))
                {
                    cmdInfo.Parameters.AddWithValue(
                        "@bd", registro.BaseDatos);

                    var resultado = await cmdInfo.ExecuteScalarAsync();

                    if (resultado == null || resultado == DBNull.Value)
                    {
                        throw new InvalidOperationException(
                            $"La base de datos '{registro.BaseDatos}' " +
                            "no existe o no está ONLINE.");
                    }

                    modeloRecuperacion = resultado.ToString()!;
                }

                // 2. Validar modelo de recuperación.

                if (input.TipoRespaldo == "Log" &&
                    modeloRecuperacion == "SIMPLE")
                {
                    throw new InvalidOperationException(
                        "No se pueden realizar respaldos de log " +
                        "con el modelo de recuperación SIMPLE.");
                }

                // 3. Validar existencia de respaldo completo previo.

                if (input.TipoRespaldo is "Diferencial" or "Log")
                {
                    using var cmdFull = new SqlCommand(@"
                        SELECT COUNT(*)
                        FROM msdb.dbo.backupset
                        WHERE database_name = @bd
                          AND type = 'D'
                          AND is_copy_only = 0
                          AND backup_finish_date IS NOT NULL;", conexion);

                    cmdFull.Parameters.AddWithValue(
                        "@bd", registro.BaseDatos);

                    int completosPrevios =
                        Convert.ToInt32(await cmdFull.ExecuteScalarAsync());

                    if (completosPrevios == 0)
                    {
                        throw new InvalidOperationException(
                            "No existe un respaldo completo válido " +
                            "registrado. Ejecuta primero un respaldo completo.");
                    }
                }

                // 4. Resolver carpeta de destino.

                string carpetaDestino;

                if (input.TipoDestino == "Remoto")
                {
                    if (string.IsNullOrWhiteSpace(input.RutaPersonalizada) ||
                        !input.RutaPersonalizada.Trim().StartsWith(@"\\"))
                    {
                        throw new InvalidOperationException(
                            "Para el destino remoto debes indicar una " +
                            "ruta UNC válida.");
                    }

                    carpetaDestino = input.RutaPersonalizada.Trim();
                }
                else if (!string.IsNullOrWhiteSpace(input.RutaPersonalizada))
                {
                    carpetaDestino = input.RutaPersonalizada.Trim();
                }
                else
                {
                    using var cmdPath = new SqlCommand(
                        "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') " +
                        "AS NVARCHAR(4000));", conexion);

                    carpetaDestino =
                        (await cmdPath.ExecuteScalarAsync())?.ToString()
                        ?? throw new InvalidOperationException(
                            "No se pudo obtener la ruta predeterminada de respaldos.");
                }

                // 5. Construir nombre único del archivo.

                string extension =
                    input.TipoRespaldo == "Log" ? "trn" : "bak";

                string etiquetaTipo = input.TipoRespaldo.ToUpperInvariant();

                string nombreArchivo =
                    $"{registro.BaseDatos}_{etiquetaTipo}_" +
                    $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.{extension}";

                string rutaCompleta =
                    Path.Combine(carpetaDestino, nombreArchivo);

                registro.RutaArchivo = rutaCompleta;

                await _context.SaveChangesAsync();

                // 6. Construir opciones de respaldo.

                var clausulasWith = new List<string>
                {
                    "INIT",
                    "CHECKSUM",
                    "STATS = 10"
                };

                if (input.TipoRespaldo == "Diferencial")
                    clausulasWith.Add("DIFFERENTIAL");

                if (input.CopyOnly)
                    clausulasWith.Add("COPY_ONLY");

                if (input.UsarCompresion)
                    clausulasWith.Add("COMPRESSION");

                if (input.UsarCifrado)
                {
                    if (string.IsNullOrWhiteSpace(
                            input.NombreCertificadoCifrado) ||
                        !NombreSqlValido.IsMatch(
                            input.NombreCertificadoCifrado.Trim()))
                    {
                        throw new InvalidOperationException(
                            "Debes indicar un certificado válido " +
                            "existente en el servidor SQL.");
                    }

                    clausulasWith.Add(
                        $"ENCRYPTION (ALGORITHM = AES_256, " +
                        $"SERVER CERTIFICATE = " +
                        $"[{input.NombreCertificadoCifrado.Trim()}])");
                }

                if (input.TruncarLog && input.TipoRespaldo != "Log")
                {
                    opcionesTexto.Add(
                        "La opción de log solo aplica al respaldo de log");

                    registro.OpcionesAplicadas =
                        string.Join(", ", opcionesTexto);
                }

                string bdSegura =
                    NombreSeguroSql(registro.BaseDatos);

                string rutaSql = TextoSqlSeguro(rutaCompleta);

                string sentenciaBackup =
                    input.TipoRespaldo == "Log"
                    ? $"BACKUP LOG {bdSegura} " +
                      $"TO DISK = N'{rutaSql}' " +
                      $"WITH {string.Join(", ", clausulasWith)};"
                    : $"BACKUP DATABASE {bdSegura} " +
                      $"TO DISK = N'{rutaSql}' " +
                      $"WITH {string.Join(", ", clausulasWith)};";

                // 7. Ejecutar respaldo.

                using (var cmdBackup = new SqlCommand(
                    sentenciaBackup, conexion))
                {
                    cmdBackup.CommandTimeout = 0;
                    await cmdBackup.ExecuteNonQueryAsync();
                }

                // 8. Verificar integridad.

                using (var cmdVerify = new SqlCommand(
                    $"RESTORE VERIFYONLY FROM DISK = N'{rutaSql}' " +
                    "WITH CHECKSUM;", conexion))
                {
                    cmdVerify.CommandTimeout = 0;
                    await cmdVerify.ExecuteNonQueryAsync();
                }

                // 9. Obtener tamaño del respaldo exacto.

                using (var cmdSize = new SqlCommand(@"
                    SELECT TOP (1)
                        CAST(bs.backup_size / 1048576.0 AS DECIMAL(18,2))
                    FROM msdb.dbo.backupset bs
                    INNER JOIN msdb.dbo.backupmediafamily bmf
                        ON bs.media_set_id = bmf.media_set_id
                    WHERE bs.database_name = @bd
                      AND bmf.physical_device_name = @ruta
                    ORDER BY bs.backup_finish_date DESC;", conexion))
                {
                    cmdSize.Parameters.AddWithValue(
                        "@bd", registro.BaseDatos);

                    cmdSize.Parameters.AddWithValue(
                        "@ruta", rutaCompleta);

                    var tam = await cmdSize.ExecuteScalarAsync();

                    if (tam != null && tam != DBNull.Value)
                        registro.TamanoMB = Convert.ToDecimal(tam);
                }

                // 10. Registrar éxito.

                registro.Estado = "Exitoso";
                registro.FechaFin = DateTime.Now;

                await _context.SaveChangesAsync();

                return (true,
                    $"Respaldo {input.TipoRespaldo} de " +
                    $"'{registro.BaseDatos}' completado y verificado: " +
                    rutaCompleta);
            }
            catch (Exception ex)
            {
                registro.Estado = "Fallido";
                registro.FechaFin = DateTime.Now;
                registro.DetalleError = ex.Message;

                await _context.SaveChangesAsync();

                return (false,
                    $"Error al ejecutar el respaldo: {ex.Message}");
            }
        }

        // =========================================================
        // RESTAURAR RESPALDO
        // =========================================================

        public async Task<(bool Exito, string Mensaje)> RestaurarRespaldoAsync(
            int idInstancia,
            string rutaArchivo,
            string baseDestino,
            string usuarioSolicitante)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.IdInstancia == idInstancia && s.Activa);

            if (servidor == null)
                return (false, "Instancia no encontrada o inactiva.");

            if (string.IsNullOrWhiteSpace(rutaArchivo))
                return (false, "Debes indicar la ruta del respaldo.");

            rutaArchivo = rutaArchivo.Trim();

            // La restauración de log requiere una cadena de restauración.
            if (Path.GetExtension(rutaArchivo).Equals(
                ".trn", StringComparison.OrdinalIgnoreCase))
            {
                return (false,
                    "La restauración directa de archivos .trn no está " +
                    "habilitada. Primero se debe restaurar el respaldo " +
                    "completo con NORECOVERY y después aplicar los logs.");
            }

            if (!Path.GetExtension(rutaArchivo).Equals(
                ".bak", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "El archivo debe tener extensión .bak.");
            }

            if (string.IsNullOrWhiteSpace(baseDestino) ||
                !NombreSqlValido.IsMatch(baseDestino.Trim()))
            {
                return (false,
                    "El nombre de la base de datos de destino no es válido.");
            }

            var registro = new OperacionRespaldo
            {
                IdInstancia = servidor.IdInstancia,
                AliasInstancia = servidor.Alias,
                BaseDatos = baseDestino.Trim(),
                TipoOperacion = "Restauracion",
                TipoRespaldo = "Restore",
                TipoDestino = rutaArchivo.StartsWith(@"\\")
                    ? "Remoto"
                    : "Local",
                OpcionesAplicadas = "VERIFYONLY, REPLACE, RECOVERY, CHECKSUM",
                RutaArchivo = rutaArchivo,
                Estado = "En ejecucion",
                UsuarioSolicitante = usuarioSolicitante,
                FechaInicio = DateTime.Now
            };

            _context.OperacionesRespaldo.Add(registro);
            await _context.SaveChangesAsync();

            bool baseEnSingleUser = false;

            try
            {
                using var conexion = CrearConexion(servidor);
                await conexion.OpenAsync();

                string rutaSql = TextoSqlSeguro(rutaArchivo);
                string destinoSeguro = NombreSeguroSql(registro.BaseDatos);

                // 1. Verificar archivo.

                using (var cmdVerify = new SqlCommand(
                    $"RESTORE VERIFYONLY FROM DISK = N'{rutaSql}' " +
                    "WITH CHECKSUM;", conexion))
                {
                    cmdVerify.CommandTimeout = 0;
                    await cmdVerify.ExecuteNonQueryAsync();
                }

                // 2. Obtener archivos lógicos del respaldo.

                var archivos =
                    new List<(string Logico, string Tipo, string Fisico)>();

                using (var cmdFiles = new SqlCommand(
                    $"RESTORE FILELISTONLY FROM DISK = N'{rutaSql}';",
                    conexion))
                using (var reader = await cmdFiles.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        archivos.Add((
                            reader["LogicalName"].ToString()!,
                            reader["Type"].ToString()!,
                            reader["PhysicalName"].ToString()!
                        ));
                    }
                }

                if (!archivos.Any())
                {
                    throw new InvalidOperationException(
                        "El respaldo no contiene archivos para restaurar.");
                }

                // 3. Comprobar si existe la base destino.

                bool existeBase;

                using (var cmdCheckDb = new SqlCommand(
                    "SELECT CASE WHEN DB_ID(@bd) IS NULL " +
                    "THEN 0 ELSE 1 END;", conexion))
                {
                    cmdCheckDb.Parameters.AddWithValue(
                        "@bd", registro.BaseDatos);

                    existeBase =
                        Convert.ToInt32(await cmdCheckDb.ExecuteScalarAsync()) == 1;
                }

                if (existeBase)
                {
                    using var cmdSingle = new SqlCommand(
                        $"ALTER DATABASE {destinoSeguro} " +
                        "SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
                        conexion);

                    await cmdSingle.ExecuteNonQueryAsync();
                    baseEnSingleUser = true;
                }

                // 4. Preparar ubicaciones de archivos.

                var movimientos = new List<string>();

                string sufijoUnico =
                    DateTime.Now.ToString("yyyyMMddHHmmssfff");

                int indiceData = 0;
                int indiceLog = 0;
                int indiceOtros = 0;

                foreach (var archivo in archivos)
                {
                    string carpeta =
                        Path.GetDirectoryName(archivo.Fisico)
                        ?? throw new InvalidOperationException(
                            "No se pudo determinar la carpeta original " +
                            "de los archivos de la base.");

                    string nuevoArchivo;

                    if (archivo.Tipo == "D")
                    {
                        nuevoArchivo =
                            $"{registro.BaseDatos}_Restored_" +
                            $"{sufijoUnico}_{++indiceData}.mdf";
                    }
                    else if (archivo.Tipo == "L")
                    {
                        nuevoArchivo =
                            $"{registro.BaseDatos}_Restored_" +
                            $"{sufijoUnico}_{++indiceLog}.ldf";
                    }
                    else
                    {
                        nuevoArchivo =
                            $"{registro.BaseDatos}_Restored_" +
                            $"{sufijoUnico}_{++indiceOtros}.ndf";
                    }

                    string nuevaRuta = Path.Combine(
                        carpeta, nuevoArchivo);

                    string nuevaRutaSql = TextoSqlSeguro(nuevaRuta);
                    string logicoSql = TextoSqlSeguro(archivo.Logico);

                    movimientos.Add(
                        $"MOVE N'{logicoSql}' TO N'{nuevaRutaSql}'");
                }

                // 5. Ejecutar restauración.

                string sqlRestore = $@"
                    RESTORE DATABASE {destinoSeguro}
                    FROM DISK = N'{rutaSql}'
                    WITH {string.Join(", ", movimientos)},
                    REPLACE, RECOVERY, CHECKSUM, STATS = 10;";

                using (var cmdRestore = new SqlCommand(
                    sqlRestore, conexion))
                {
                    cmdRestore.CommandTimeout = 0;
                    await cmdRestore.ExecuteNonQueryAsync();
                }

                // 6. Restaurar acceso multiusuario.

                if (baseEnSingleUser)
                {
                    using var cmdMulti = new SqlCommand(
                        $"ALTER DATABASE {destinoSeguro} SET MULTI_USER;",
                        conexion);

                    await cmdMulti.ExecuteNonQueryAsync();
                    baseEnSingleUser = false;
                }

                registro.Estado = "Exitoso";
                registro.FechaFin = DateTime.Now;

                await _context.SaveChangesAsync();

                return (true,
                    $"Restauración completada correctamente sobre " +
                    $"'{registro.BaseDatos}'.");
            }
            catch (Exception ex)
            {
                // Intentar recuperar MULTI_USER si falló la restauración.

                string errorFinal = ex.Message;

                if (baseEnSingleUser)
                {
                    try
                    {
                        using var conexionRecuperacion =
                            CrearConexion(servidor);

                        await conexionRecuperacion.OpenAsync();

                        string destinoSeguro =
                            NombreSeguroSql(registro.BaseDatos);

                        using var cmdMulti = new SqlCommand(
                            $"ALTER DATABASE {destinoSeguro} " +
                            "SET MULTI_USER;", conexionRecuperacion);

                        await cmdMulti.ExecuteNonQueryAsync();
                    }
                    catch (Exception exRecuperacion)
                    {
                        errorFinal +=
                            " Además, no se pudo restablecer MULTI_USER: " +
                            exRecuperacion.Message;
                    }
                }

                registro.Estado = "Fallido";
                registro.FechaFin = DateTime.Now;
                registro.DetalleError = errorFinal;

                await _context.SaveChangesAsync();

                return (false,
                    $"Error durante la restauración: {errorFinal}");
            }
        }

        // =========================================================
        // LIMPIAR UN RESPALDO INDIVIDUAL
        // =========================================================

        public async Task<(bool Exito, string Mensaje)> LimpiarRespaldoAsync(
            int idOperacion,
            string usuarioSolicitante)
        {
            var respaldoOriginal = await _context.OperacionesRespaldo
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.IdOperacion == idOperacion);

            if (respaldoOriginal == null)
                return (false,
                    "No se encontró el registro del respaldo seleccionado.");

            // Evitar limpiar operaciones que no sean respaldos exitosos.

            if (respaldoOriginal.TipoOperacion != "Respaldo" ||
                respaldoOriginal.Estado != "Exitoso")
            {
                return (false,
                    "Solo se pueden eliminar archivos de respaldos " +
                    "completados correctamente.");
            }

            if (string.IsNullOrWhiteSpace(respaldoOriginal.RutaArchivo))
                return (false,
                    "El registro no contiene una ruta de archivo válida.");

            string rutaArchivo = respaldoOriginal.RutaArchivo.Trim();

            if (!Path.IsPathRooted(rutaArchivo))
                return (false,
                    "La ruta del respaldo no es absoluta.");

            string extension = Path.GetExtension(rutaArchivo);

            if (!extension.Equals(".bak",
                    StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".trn",
                    StringComparison.OrdinalIgnoreCase))
            {
                return (false,
                    "Solo se permite eliminar archivos .bak o .trn.");
            }

            var registroLimpieza = new OperacionRespaldo
            {
                IdInstancia = respaldoOriginal.IdInstancia,
                AliasInstancia = respaldoOriginal.AliasInstancia,
                BaseDatos = respaldoOriginal.BaseDatos,
                TipoOperacion = "Limpieza",
                TipoRespaldo = respaldoOriginal.TipoRespaldo,
                TipoDestino = respaldoOriginal.TipoDestino,
                OpcionesAplicadas =
                    "Eliminación individual de archivo de respaldo",
                RutaArchivo = rutaArchivo,
                Estado = "En ejecucion",
                UsuarioSolicitante = usuarioSolicitante,
                FechaInicio = DateTime.Now
            };

            _context.OperacionesRespaldo.Add(registroLimpieza);
            await _context.SaveChangesAsync();

            try
            {
                var servidor = await _context.InstanciasServidor
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s =>
                        s.IdInstancia == respaldoOriginal.IdInstancia &&
                        s.Activa);

                if (servidor == null)
                {
                    throw new InvalidOperationException(
                        "La instancia asociada al respaldo no está disponible.");
                }

                // File.Delete solo elimina el archivo indicado.
                // No se utiliza xp_delete_file porque puede eliminar
                // otros archivos de la misma carpeta.

                if (!File.Exists(rutaArchivo))
                {
                    throw new FileNotFoundException(
                        "El archivo no existe o no es accesible desde " +
                        "el proceso web. No se realizó ninguna eliminación.",
                        rutaArchivo);
                }

                File.Delete(rutaArchivo);

                if (File.Exists(rutaArchivo))
                {
                    throw new IOException(
                        "No se pudo confirmar la eliminación del archivo.");
                }

                registroLimpieza.Estado = "Exitoso";
                registroLimpieza.FechaFin = DateTime.Now;

                await _context.SaveChangesAsync();

                return (true,
                    $"Archivo de respaldo eliminado correctamente: " +
                    rutaArchivo);
            }
            catch (Exception ex)
            {
                registroLimpieza.Estado = "Fallido";
                registroLimpieza.FechaFin = DateTime.Now;
                registroLimpieza.DetalleError = ex.Message;

                await _context.SaveChangesAsync();

                return (false,
                    $"No se pudo limpiar el archivo de respaldo: {ex.Message}");
            }
        }
    }
}
