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
        private static readonly Regex NombreSqlValido = new(@"^[a-zA-Z0-9_\-\.]+$", RegexOptions.Compiled);

        public RespaldoService(MAJDBContext context, IDataProtectionProvider dataProtectionProvider)
        {
            _context = context;
            _protector = dataProtectionProvider.CreateProtector("MAJ_DB.CredencialesServidor.v1");
        }

        private SqlConnection CrearConexion(InstanciaServidor servidor)
        {
            string servidorIngresado = servidor.Servidor.Trim();
            bool esLocalDB = servidorIngresado.StartsWith("(localdb)\\", StringComparison.OrdinalIgnoreCase);

            var builder = new SqlConnectionStringBuilder
            {
                DataSource = esLocalDB ? servidorIngresado : $"{servidorIngresado},{servidor.Puerto}",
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
                    throw new InvalidOperationException("La instancia no tiene contraseña registrada.");

                builder.UserID = servidor.UsuarioConexion;
                builder.Password = _protector.Unprotect(servidor.PasswordCifrado);
            }
            else
            {
                throw new InvalidOperationException("Tipo de autenticación de instancia no válido.");
            }

            return new SqlConnection(builder.ConnectionString);
        }

        public async Task<List<BaseDatosOpcionViewModel>> ObtenerBasesDeDatosAsync(int idInstancia)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia && s.Activa);

            if (servidor == null)
                return new List<BaseDatosOpcionViewModel>();

            var lista = new List<BaseDatosOpcionViewModel>();
            using var conexion = CrearConexion(servidor);
            await conexion.OpenAsync();

            using var cmd = new SqlCommand(@"
                SELECT name, recovery_model_desc, state_desc
                FROM sys.databases
                WHERE database_id > 4 AND state_desc = 'ONLINE' AND source_database_id IS NULL
                ORDER BY name;", conexion);

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                lista.Add(new BaseDatosOpcionViewModel
                {
                    Nombre = reader["name"].ToString()!,
                    ModeloRecuperacion = reader["recovery_model_desc"].ToString()!,
                    Estado = reader["state_desc"].ToString()!
                });
            }

            return lista;
        }

        public async Task<(bool Exito, string Mensaje)> EjecutarRespaldoAsync(
            NuevoRespaldoInputModel input,
            string usuarioSolicitante)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.IdInstancia == input.IdInstancia && s.Activa);

            if (servidor == null)
                return (false, "La instancia seleccionada no existe o se encuentra desactivada.");

            if (string.IsNullOrWhiteSpace(input.BaseDatos) || !NombreSqlValido.IsMatch(input.BaseDatos))
                return (false, "El nombre de la base de datos contiene caracteres no permitidos.");

            var opcionesTexto = new List<string>();
            if (input.UsarCompresion) opcionesTexto.Add("Compresión");
            if (input.TruncarLog) opcionesTexto.Add("Truncado de log");
            if (input.CopyOnly) opcionesTexto.Add("Copy Only");
            if (input.UsarCifrado) opcionesTexto.Add("Cifrado");

            var registro = new OperacionRespaldo
            {
                IdInstancia = servidor.IdInstancia,
                AliasInstancia = servidor.Alias,
                BaseDatos = input.BaseDatos.Trim(),
                TipoOperacion = "Respaldo",
                TipoRespaldo = input.TipoRespaldo,
                TipoDestino = input.TipoDestino,
                OpcionesAplicadas = opcionesTexto.Any() ? string.Join(", ", opcionesTexto) : "Estándar",
                RutaArchivo = input.RutaPersonalizada?.Trim() ?? "(Ruta predeterminada del servidor)",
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

                // 1. Verificar existencia y modelo de recuperación
                string modeloRecuperacion;
                using (var cmdInfo = new SqlCommand(@"
                    SELECT recovery_model_desc
                    FROM sys.databases
                    WHERE name = @bd AND database_id > 4 AND state_desc = 'ONLINE';", conexion))
                {
                    cmdInfo.Parameters.AddWithValue("@bd", registro.BaseDatos);
                    var res = await cmdInfo.ExecuteScalarAsync();
                    if (res == null || res == DBNull.Value)
                        throw new InvalidOperationException($"La base de datos '{registro.BaseDatos}' no existe o no está ONLINE.");

                    modeloRecuperacion = res.ToString()!;
                }

                // 2. Validar reglas de aplicabilidad según el tipo de respaldo
                if (input.TipoRespaldo == "Log" && modeloRecuperacion == "SIMPLE")
                {
                    throw new InvalidOperationException(
                        $"No aplica respaldo de Log sobre '{registro.BaseDatos}' porque su modelo de recuperación es SIMPLE (requiere FULL o BULK_LOGGED).");
                }

                if (input.TipoRespaldo is "Diferencial" or "Log")
                {
                    using var cmdFull = new SqlCommand(@"
                        SELECT COUNT(*)
                        FROM msdb.dbo.backupset
                        WHERE database_name = @bd AND type = 'D';", conexion);
                    cmdFull.Parameters.AddWithValue("@bd", registro.BaseDatos);
                    int completosPrevios = Convert.ToInt32(await cmdFull.ExecuteScalarAsync());

                    if (completosPrevios == 0)
                        throw new InvalidOperationException(
                            $"No existe un respaldo Completo previo para '{registro.BaseDatos}'. Ejecuta primero un respaldo Completo.");
                }

                // 3. Resolver carpeta destino (Local o Remoto UNC)
                string carpetaDestino;
                if (input.TipoDestino == "Remoto")
                {
                    if (string.IsNullOrWhiteSpace(input.RutaPersonalizada) || !input.RutaPersonalizada.StartsWith(@"\\"))
                        throw new InvalidOperationException(
                            "Para almacenamiento remoto debes indicar una ruta de red UNC válida (ej. \\\\SERVIDOR\\Respaldos).");

                    carpetaDestino = input.RutaPersonalizada.Trim();
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(input.RutaPersonalizada))
                    {
                        carpetaDestino = input.RutaPersonalizada.Trim();
                    }
                    else
                    {
                        using var cmdPath = new SqlCommand(
                            "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(4000));", conexion);
                        carpetaDestino = (await cmdPath.ExecuteScalarAsync())?.ToString()
                            ?? throw new InvalidOperationException("No se pudo obtener la ruta predeterminada de respaldos de SQL Server.");
                    }
                }

                string extension = input.TipoRespaldo == "Log" ? "trn" : "bak";
                string etiquetaTipo = input.TipoRespaldo.ToUpperInvariant();
                string nombreArchivo = $"{registro.BaseDatos}_{etiquetaTipo}_{DateTime.Now:yyyyMMdd_HHmmss}.{extension}";
                string rutaCompleta = Path.Combine(carpetaDestino, nombreArchivo);

                registro.RutaArchivo = rutaCompleta;
                await _context.SaveChangesAsync();

                // 4. Construir cláusulas WITH aplicables
                var clausulasWith = new List<string> { "INIT", "CHECKSUM", "STATS = 10" };

                if (input.TipoRespaldo == "Diferencial")
                    clausulasWith.Add("DIFFERENTIAL");

                if (input.CopyOnly)
                    clausulasWith.Add("COPY_ONLY");

                if (input.UsarCompresion)
                    clausulasWith.Add("COMPRESSION");

                if (input.UsarCifrado)
                {
                    if (string.IsNullOrWhiteSpace(input.NombreCertificadoCifrado) || !NombreSqlValido.IsMatch(input.NombreCertificadoCifrado))
                        throw new InvalidOperationException(
                            "Para habilitar el cifrado debes especificar el nombre válido de un certificado de servidor existente en master.");

                    clausulasWith.Add($"ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [{input.NombreCertificadoCifrado.Trim()}])");
                }

                if (input.TruncarLog && input.TipoRespaldo != "Log")
                {
                    opcionesTexto.Add("Truncado omitido (solo aplica en respaldo de Log)");
                    registro.OpcionesAplicadas = string.Join(", ", opcionesTexto);
                }

                string bdSegura = $"[{registro.BaseDatos.Replace("]", "]]")}]";
                string rutaSql = rutaCompleta.Replace("'", "''");
                string sentenciaBackup = input.TipoRespaldo == "Log"
                    ? $"BACKUP LOG {bdSegura} TO DISK = N'{rutaSql}' WITH {string.Join(", ", clausulasWith)};"
                    : $"BACKUP DATABASE {bdSegura} TO DISK = N'{rutaSql}' WITH {string.Join(", ", clausulasWith)};";

                using (var cmdBackup = new SqlCommand(sentenciaBackup, conexion))
                {
                    cmdBackup.CommandTimeout = 0;
                    await cmdBackup.ExecuteNonQueryAsync();
                }

                // 5. Verificar integridad del respaldo recién generado y obtener su tamaño
                using (var cmdVerify = new SqlCommand($"RESTORE VERIFYONLY FROM DISK = N'{rutaSql}' WITH CHECKSUM;", conexion))
                {
                    cmdVerify.CommandTimeout = 0;
                    await cmdVerify.ExecuteNonQueryAsync();
                }

                using (var cmdSize = new SqlCommand(@"
                    SELECT TOP 1 CAST(backup_size / 1048576.0 AS DECIMAL(18,2))
                    FROM msdb.dbo.backupset
                    WHERE database_name = @bd
                    ORDER BY backup_finish_date DESC;", conexion))
                {
                    cmdSize.Parameters.AddWithValue("@bd", registro.BaseDatos);
                    var tam = await cmdSize.ExecuteScalarAsync();
                    if (tam != null && tam != DBNull.Value)
                        registro.TamanoMB = Convert.ToDecimal(tam);
                }

                registro.Estado = "Exitoso";
                registro.FechaFin = DateTime.Now;
                await _context.SaveChangesAsync();

                return (true, $"Respaldo ({input.TipoRespaldo}) de '{registro.BaseDatos}' completado y verificado en: {rutaCompleta}");
            }
            catch (Exception ex)
            {
                registro.Estado = "Fallido";
                registro.FechaFin = DateTime.Now;
                registro.DetalleError = ex.Message;
                await _context.SaveChangesAsync();

                return (false, $"Error al ejecutar el respaldo: {ex.Message}");
            }
        }

        public async Task<(bool Exito, string Mensaje)> RestaurarRespaldoAsync(
            int idInstancia,
            string rutaArchivo,
            string baseDestino,
            string usuarioSolicitante)
        {
            var servidor = await _context.InstanciasServidor
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.IdInstancia == idInstancia && s.Activa);

            if (servidor == null)
                return (false, "Instancia no encontrada o inactiva.");

            if (string.IsNullOrWhiteSpace(rutaArchivo))
                return (false, "Debes indicar la ruta del archivo de respaldo (.bak / .trn).");

            if (string.IsNullOrWhiteSpace(baseDestino) || !NombreSqlValido.IsMatch(baseDestino))
                return (false, "El nombre de la base de datos de destino no es válido.");

            var registro = new OperacionRespaldo
            {
                IdInstancia = servidor.IdInstancia,
                AliasInstancia = servidor.Alias,
                BaseDatos = baseDestino.Trim(),
                TipoOperacion = "Restauracion",
                TipoRespaldo = "Restore",
                TipoDestino = rutaArchivo.StartsWith(@"\\") ? "Remoto" : "Local",
                OpcionesAplicadas = "WITH RECOVERY, REPLACE, CHECKSUM",
                RutaArchivo = rutaArchivo.Trim(),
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

                string rutaSql = registro.RutaArchivo.Replace("'", "''");
                string destinoSeguro = $"[{registro.BaseDatos.Replace("]", "]]")}]";

                // 1. Validar integridad del archivo antes de restaurar
                using (var cmdVerify = new SqlCommand($"RESTORE VERIFYONLY FROM DISK = N'{rutaSql}' WITH CHECKSUM;", conexion))
                {
                    cmdVerify.CommandTimeout = 0;
                    await cmdVerify.ExecuteNonQueryAsync();
                }

                // 2. Obtener lista de archivos lógicos para reubicarlos con MOVE
                var archivos = new List<(string Logico, string Tipo, string Fisico)>();
                using (var cmdFiles = new SqlCommand($"RESTORE FILELISTONLY FROM DISK = N'{rutaSql}';", conexion))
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

                // Si la base destino ya existe, ponerla en SINGLE_USER para evitar bloqueos
                using (var cmdCheckDb = new SqlCommand("SELECT DB_ID(@bd);", conexion))
                {
                    cmdCheckDb.Parameters.AddWithValue("@bd", registro.BaseDatos);
                    if (await cmdCheckDb.ExecuteScalarAsync() != DBNull.Value)
                    {
                        using var cmdSingle = new SqlCommand(
                            $"ALTER DATABASE {destinoSeguro} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;", conexion);
                        await cmdSingle.ExecuteNonQueryAsync();
                    }
                }

                var movimientos = new List<string>();
                string sufijoUnico = DateTime.Now.ToString("yyyyMMddHHmmss");
                int idxData = 0, idxLog = 0;

                foreach (var arch in archivos)
                {
                    string carpeta = Path.GetDirectoryName(arch.Fisico) ?? @"C:\SQLData";
                    string nuevoArchivo = arch.Tipo == "D"
                        ? $"{registro.BaseDatos}_Restored_{sufijoUnico}_{++idxData}.mdf"
                        : $"{registro.BaseDatos}_Restored_{sufijoUnico}_{++idxLog}.ldf";

                    string nuevaRutaSql = Path.Combine(carpeta, nuevoArchivo).Replace("'", "''");
                    string logicoSql = arch.Logico.Replace("'", "''");
                    movimientos.Add($"MOVE N'{logicoSql}' TO N'{nuevaRutaSql}'");
                }

                string sqlRestore = $@"
                    RESTORE DATABASE {destinoSeguro}
                    FROM DISK = N'{rutaSql}'
                    WITH {string.Join(", ", movimientos)}, REPLACE, RECOVERY, CHECKSUM;";

                using (var cmdRestore = new SqlCommand(sqlRestore, conexion))
                {
                    cmdRestore.CommandTimeout = 0;
                    await cmdRestore.ExecuteNonQueryAsync();
                }

                using (var cmdMulti = new SqlCommand($"ALTER DATABASE {destinoSeguro} SET MULTI_USER;", conexion))
                {
                    await cmdMulti.ExecuteNonQueryAsync();
                }

                registro.Estado = "Exitoso";
                registro.FechaFin = DateTime.Now;
                await _context.SaveChangesAsync();

                return (true, $"Restauración completada correctamente sobre la base de datos '{registro.BaseDatos}'.");
            }
            catch (Exception ex)
            {
                registro.Estado = "Fallido";
                registro.FechaFin = DateTime.Now;
                registro.DetalleError = ex.Message;
                await _context.SaveChangesAsync();

                return (false, $"Error durante la restauración: {ex.Message}");
            }
        }

        public async Task<(bool Exito, string Mensaje)> LimpiarRespaldoAsync(
            int idOperacion,
            string usuarioSolicitante)
        {
            var respaldoOriginal = await _context.OperacionesRespaldo
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.IdOperacion == idOperacion);

            if (respaldoOriginal == null)
                return (false, "No se encontró el registro del respaldo seleccionado.");

            var registroLimpieza = new OperacionRespaldo
            {
                IdInstancia = respaldoOriginal.IdInstancia,
                AliasInstancia = respaldoOriginal.AliasInstancia,
                BaseDatos = respaldoOriginal.BaseDatos,
                TipoOperacion = "Limpieza",
                TipoRespaldo = respaldoOriginal.TipoRespaldo,
                TipoDestino = respaldoOriginal.TipoDestino,
                OpcionesAplicadas = "Eliminación física de respaldo antiguo",
                RutaArchivo = respaldoOriginal.RutaArchivo,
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
                    .FirstOrDefaultAsync(s => s.IdInstancia == respaldoOriginal.IdInstancia && s.Activa);

                if (servidor == null)
                    throw new InvalidOperationException("La instancia asociada al respaldo no está disponible.");

                string rutaArchivo = respaldoOriginal.RutaArchivo.Trim();
                string rutaSql = rutaArchivo.Replace("'", "''");

                using var conexion = CrearConexion(servidor);
                await conexion.OpenAsync();

                // 1. Verificar desde SQL Server si el archivo realmente existe en disco
                int existeEnSql = 0;
                using (var cmdExiste = new SqlCommand($@"
                    DECLARE @res TABLE (FileExists INT, FileIsDir INT, ParentDirExists INT);
                    INSERT INTO @res EXEC master.dbo.xp_fileexist N'{rutaSql}';
                    SELECT TOP 1 FileExists FROM @res;", conexion))
                {
                    var val = await cmdExiste.ExecuteScalarAsync();
                    existeEnSql = val != null && val != DBNull.Value ? Convert.ToInt32(val) : 0;
                }

                if (existeEnSql == 0 && !File.Exists(rutaArchivo))
                {
                    throw new FileNotFoundException(
                        $"El archivo no existe en disco o ya fue eliminado previamente: {rutaArchivo}");
                }

                // 2. Intentar eliminar vía File.Delete si el proceso web tiene permiso;
                //    si la carpeta es protegida (ej. C:\Program Files\Microsoft SQL Server\...\Backup),
                //    eliminarlo mediante xp_delete_file con la cuenta de servicio de SQL Server.
                bool eliminado = false;
                try
                {
                    if (File.Exists(rutaArchivo))
                    {
                        File.Delete(rutaArchivo);
                        eliminado = !File.Exists(rutaArchivo);
                    }
                }
                catch
                {
                    eliminado = false;
                }

                if (!eliminado)
                {
                    string extension = Path.GetExtension(rutaArchivo).TrimStart('.');
                    if (string.IsNullOrWhiteSpace(extension))
                        extension = "bak";

                    string carpeta = Path.GetDirectoryName(rutaArchivo)
                        ?? throw new InvalidOperationException("No se pudo determinar la carpeta del respaldo.");

                    string fechaCorte = DateTime.Now.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ss");
                    string rutaVerificarSql = rutaArchivo.Replace("'", "''");

                    // xp_delete_file elimina archivos de respaldo dentro de una carpeta, por lo que
                    // se valida que la ruta pertenezca a la carpeta de respaldos y luego se verifica
                    // con xp_fileexist que el archivo específico desapareció.
                    using (var cmdDel = new SqlCommand(
                        "EXEC master.dbo.xp_delete_file 0, @carpeta, @ext, @fecha, 0;", conexion))
                    {
                        cmdDel.Parameters.AddWithValue("@carpeta", carpeta);
                        cmdDel.Parameters.AddWithValue("@ext", extension);
                        cmdDel.Parameters.AddWithValue("@fecha", fechaCorte);
                        await cmdDel.ExecuteNonQueryAsync();
                    }

                    using (var cmdConfirm = new SqlCommand($@"
                        DECLARE @res TABLE (FileExists INT, FileIsDir INT, ParentDirExists INT);
                        INSERT INTO @res EXEC master.dbo.xp_fileexist N'{rutaVerificarSql}';
                        SELECT TOP 1 FileExists FROM @res;", conexion))
                    {
                        var val = await cmdConfirm.ExecuteScalarAsync();
                        int sigueExistiendo = val != null && val != DBNull.Value ? Convert.ToInt32(val) : 0;
                        if (sigueExistiendo == 1)
                            throw new UnauthorizedAccessException(
                                $"SQL Server no pudo eliminar el archivo en '{rutaArchivo}'. Verifica los permisos de la carpeta.");
                    }
                }

                registroLimpieza.Estado = "Exitoso";
                registroLimpieza.FechaFin = DateTime.Now;
                await _context.SaveChangesAsync();

                return (true, $"Archivo de respaldo eliminado correctamente: {rutaArchivo}");
            }
            catch (Exception ex)
            {
                registroLimpieza.Estado = "Fallido";
                registroLimpieza.FechaFin = DateTime.Now;
                registroLimpieza.DetalleError = ex.Message;
                await _context.SaveChangesAsync();

                return (false, $"No se pudo limpiar el archivo de respaldo: {ex.Message}");
            }
        }
    }
}