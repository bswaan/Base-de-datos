
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using MAJ_DB.Models;
using MAJ_DB.ViewModels;

namespace MAJ_DB.Services
{
    public class ConexionServidorService
    {
        private readonly IDataProtector _protector;

        public ConexionServidorService(
            IDataProtectionProvider dataProtectionProvider)
        {
            _protector = dataProtectionProvider.CreateProtector(
                "MAJ_DB.CredencialesServidor.v1");
        }

        public SqlConnection CrearConexion(
            InstanciaServidor instancia)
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

            return new SqlConnection(constructor.ConnectionString);
        }

        public async Task<MetricasRendimientoViewModel>
            ObtenerMetricasAsync(InstanciaServidor instancia)
        {
            using var conexion = CrearConexion(instancia);

            await conexion.OpenAsync();

            const string consulta = @"
                SELECT
                    (
                        SELECT TOP (1)
                            record.value(
                                '(./Record/SchedulerMonitorEvent/SystemHealth/ProcessUtilization)[1]',
                                'int'
                            )
                        FROM
                        (
                            SELECT CAST(record AS XML) AS record
                            FROM sys.dm_os_ring_buffers
                            WHERE ring_buffer_type =
                                N'RING_BUFFER_SCHEDULER_MONITOR'
                              AND record LIKE N'%<SystemHealth>%'
                        ) AS DatosCPU
                        ORDER BY record.value(
                            '(./Record/@id)[1]',
                            'bigint'
                        ) DESC
                    ) AS UsoCPU,

                    (
                        SELECT physical_memory_in_use_kb / 1024.0
                        FROM sys.dm_os_process_memory
                    ) AS MemoriaSQL,

                    (
                        SELECT
                            SUM(io_stall_read_ms) * 1.0 /
                            NULLIF(SUM(num_of_reads), 0)
                        FROM sys.dm_io_virtual_file_stats(NULL, NULL)
                    ) AS LatenciaLectura,

                    (
                        SELECT
                            SUM(io_stall_write_ms) * 1.0 /
                            NULLIF(SUM(num_of_writes), 0)
                        FROM sys.dm_io_virtual_file_stats(NULL, NULL)
                    ) AS LatenciaEscritura;
            ";

            using var comando = new SqlCommand(consulta, conexion);

           var metricas = new MetricasRendimientoViewModel
{
    FechaMedicion = DateTime.Now
};

using (var lector = await comando.ExecuteReaderAsync())
{
    if (await lector.ReadAsync())
    {
        metricas.UsoCpuPorcentaje =
            lector.IsDBNull(0) ? null :
            Convert.ToDecimal(lector.GetValue(0));

        metricas.MemoriaSqlMB =
            lector.IsDBNull(1) ? null :
            Convert.ToDecimal(lector.GetValue(1));

        metricas.LatenciaLecturaMs =
            lector.IsDBNull(2) ? null :
            Convert.ToDecimal(lector.GetValue(2));

        metricas.LatenciaEscrituraMs =
            lector.IsDBNull(3) ? null :
            Convert.ToDecimal(lector.GetValue(3));
    }
}

// Obtener RAM total y disponible del servidor.
const string consultaRecursos = @"
    SELECT
        total_physical_memory_kb / 1024.0 AS RAMTotalMB,
        available_physical_memory_kb / 1024.0 AS RAMDisponibleMB
    FROM sys.dm_os_sys_memory;

    SELECT
        SUM(v.total_bytes) / 1048576.0 AS AlmacenamientoAsignadoMB,
        SUM(v.available_bytes) / 1048576.0 AS AlmacenamientoDisponibleMB
    FROM (
        SELECT
            vs.volume_mount_point,
            MAX(vs.total_bytes) AS total_bytes,
            MAX(vs.available_bytes) AS available_bytes
        FROM sys.master_files mf
        CROSS APPLY sys.dm_os_volume_stats(
            mf.database_id,
            mf.file_id
        ) vs
        GROUP BY vs.volume_mount_point
    ) v;
";

using var comandoRecursos =
    new SqlCommand(consultaRecursos, conexion);

using var lectorRecursos =
    await comandoRecursos.ExecuteReaderAsync();

// Primera consulta: memoria RAM.
if (await lectorRecursos.ReadAsync())
{
    metricas.RAMTotalMB =
        lectorRecursos.IsDBNull(0)
            ? null
            : Convert.ToDecimal(lectorRecursos.GetValue(0));

    metricas.RAMDisponibleMB =
        lectorRecursos.IsDBNull(1)
            ? null
            : Convert.ToDecimal(lectorRecursos.GetValue(1));
}

// Segunda consulta: almacenamiento.
if (await lectorRecursos.NextResultAsync() &&
    await lectorRecursos.ReadAsync())
{
    metricas.AlmacenamientoAsignadoMB =
        lectorRecursos.IsDBNull(0)
            ? null
            : Convert.ToDecimal(lectorRecursos.GetValue(0));

    metricas.AlmacenamientoDisponibleMB =
        lectorRecursos.IsDBNull(1)
            ? null
            : Convert.ToDecimal(lectorRecursos.GetValue(1));
}

            return metricas;
        }
    }
}
