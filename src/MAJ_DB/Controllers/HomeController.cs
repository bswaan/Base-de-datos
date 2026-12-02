
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using MAJ_DB.Models.ViewModels;

namespace MAJ_DB.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly MAJDBContext _context;
    private readonly IDataProtector _protector;

    public HomeController(
        MAJDBContext context,
        IDataProtectionProvider dataProtectionProvider)
    {
        _context = context;

        _protector = dataProtectionProvider.CreateProtector(
            "MAJ_DB.CredencialesServidor.v1");
    }

    public async Task<IActionResult> Index()
    {
        var servidores = await _context.InstanciasServidor
            .AsNoTracking()
            .Where(s => s.Activa)
            .ToListAsync();

        var overview = new List<ServidorOverviewViewModel>();

        foreach (var servidor in servidores)
        {
            var datos = new ServidorOverviewViewModel
            {
                IdInstancia = servidor.IdInstancia,
                Alias = servidor.Alias,
                Servidor = servidor.Servidor,
                Plataforma = servidor.Plataforma,
                EstadoMonitoreo = "Sin comprobar"
            };

            // Comprobar si el monitoreo está habilitado.
            if (!servidor.MonitoreoHabilitado)
            {
                datos.EstadoMonitoreo = "Deshabilitado";
                overview.Add(datos);
                continue;
            }

            try
            {
                // Detectar si se trata de LocalDB.
                bool esLocalDB = servidor.Servidor.Trim().StartsWith(
                    "(localdb)\\",
                    StringComparison.OrdinalIgnoreCase);

                // Construir la cadena de conexión.
                var constructor = new SqlConnectionStringBuilder
                {
                    DataSource = esLocalDB
                        ? servidor.Servidor.Trim()
                        : $"{servidor.Servidor},{servidor.Puerto}",

                    Encrypt = servidor.Encrypt,
                    TrustServerCertificate =
                        servidor.TrustServerCertificate,

                    ConnectTimeout = 10
                };

                // Configurar autenticación.
                if (esLocalDB &&
                    servidor.TipoAutenticacion != "Windows")
                {
                    throw new InvalidOperationException(
                        "LocalDB requiere autenticación de Windows.");
                }

                if (servidor.TipoAutenticacion == "Windows")
                {
                    constructor.IntegratedSecurity = true;
                }
                else if (servidor.TipoAutenticacion == "SQL")
                {
                    if (string.IsNullOrEmpty(
                        servidor.PasswordCifrado))
                    {
                        throw new InvalidOperationException(
                            "No hay credenciales registradas.");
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

                using var conexion = new SqlConnection(
                    constructor.ConnectionString);

                await conexion.OpenAsync();

                // Consultar información general y métricas del servidor.
                const string consulta = @"
                    SELECT
                        SERVERPROPERTY('ProductVersion') AS VersionMotor,
                        SERVERPROPERTY('MachineName') AS Host,
                        CONNECTIONPROPERTY('local_net_address') AS DireccionIP,
                        si.cpu_count AS ProcesadoresLogicos,
                        si.scheduler_count AS PlanificadoresCPU,
                        si.sqlserver_start_time AS HoraArranque,
                        sm.total_physical_memory_kb / 1024.0 AS RAMTotalMB,
                        sm.available_physical_memory_kb / 1024.0 AS RAMDisponibleMB,
                        pm.physical_memory_in_use_kb / 1024.0 AS RAMUtilizadaSQLServerMB,
                        hi.host_platform AS SistemaOperativo,
                        cpu.PorcentajeUsoCPU,
                        almacenamiento.CapacidadGB,
                        almacenamiento.DisponibleGB,
                        almacenamiento.UtilizadoGB
                    FROM sys.dm_os_sys_info si
                    CROSS JOIN sys.dm_os_sys_memory sm
                    CROSS JOIN sys.dm_os_process_memory pm
                    CROSS JOIN sys.dm_os_host_info hi

                    OUTER APPLY (
                        SELECT TOP (1)
                            TRY_CONVERT(xml, rb.record) AS Registro
                        FROM sys.dm_os_ring_buffers rb
                        WHERE rb.ring_buffer_type =
                            N'RING_BUFFER_SCHEDULER_MONITOR'
                            AND rb.record LIKE N'%<SystemHealth>%'
                        ORDER BY rb.timestamp DESC
                    ) registroCPU

                    OUTER APPLY (
                        SELECT
                            registroCPU.Registro.value(
                                '(./Record/SchedulerMonitorEvent/SystemHealth/ProcessUtilization)[1]',
                                'int'
                            ) AS PorcentajeUsoCPU
                        WHERE registroCPU.Registro IS NOT NULL
                    ) cpu

                    OUTER APPLY (
                        SELECT
                            SUM(v.total_bytes) / 1073741824.0 AS CapacidadGB,
                            SUM(v.available_bytes) / 1073741824.0 AS DisponibleGB,
                            SUM(v.total_bytes - v.available_bytes) / 1073741824.0 AS UtilizadoGB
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
                        ) v
                    ) almacenamiento;";

                using (var comando = new SqlCommand(
                    consulta,
                    conexion))
                {
                    using var lector = await comando.ExecuteReaderAsync();

                    if (await lector.ReadAsync())
                    {
                        datos.VersionMotor =
                            lector["VersionMotor"].ToString() ?? "";

                        datos.Host =
                            lector["Host"].ToString() ?? "";

                        datos.DireccionIP =
                            lector["DireccionIP"] == DBNull.Value
                                ? "No disponible"
                                : lector["DireccionIP"].ToString()!;

                        datos.SistemaOperativo =
                            lector["SistemaOperativo"].ToString() ?? "";

                        datos.HoraArranque =
                            Convert.ToDateTime(lector["HoraArranque"]);

                        datos.ProcesadoresLogicos =
                            Convert.ToInt32(
                                lector["ProcesadoresLogicos"]);

                        datos.PlanificadoresCPU =
                            Convert.ToInt32(
                                lector["PlanificadoresCPU"]);

                        // Utilización de CPU de SQL Server.
                        datos.PorcentajeUsoCPU =
                            lector["PorcentajeUsoCPU"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lector["PorcentajeUsoCPU"]);

                        // Memoria RAM.
                        datos.RAMTotalMB =
                            Convert.ToDecimal(lector["RAMTotalMB"]);

                        datos.RAMDisponibleMB =
                            Convert.ToDecimal(lector["RAMDisponibleMB"]);

                        datos.RAMUtilizadaSQLServerMB =
                            Convert.ToDecimal(
                                lector["RAMUtilizadaSQLServerMB"]);

                        // Almacenamiento.
                        datos.AlmacenamientoAsignadoMB =
                            lector["CapacidadGB"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lector["CapacidadGB"]) * 1024;

                        datos.AlmacenamientoDisponibleMB =
                            lector["DisponibleGB"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lector["DisponibleGB"]) * 1024;

                        datos.AlmacenamientoUtilizadoMB =
                            lector["UtilizadoGB"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lector["UtilizadoGB"]) * 1024;
                    }
                }

                // Consultar IO Stall de manera independiente.
                // Son promedios acumulados desde el inicio de SQL Server
                // o desde el último reinicio de las estadísticas.
                const string consultaIO = @"
                    SELECT
                        CAST(
                            SUM(io_stall_read_ms) AS decimal(18,2)
                        ) / NULLIF(SUM(num_of_reads), 0)
                            AS LatenciaLecturaMs,

                        CAST(
                            SUM(io_stall_write_ms) AS decimal(18,2)
                        ) / NULLIF(SUM(num_of_writes), 0)
                            AS LatenciaEscrituraMs
                    FROM sys.dm_io_virtual_file_stats(NULL, NULL);";

                try
                {
                    using var comandoIO = new SqlCommand(
                        consultaIO,
                        conexion);

                    using var lectorIO =
                        await comandoIO.ExecuteReaderAsync();

                    if (await lectorIO.ReadAsync())
                    {
                        datos.LatenciaLecturaMs =
                            lectorIO["LatenciaLecturaMs"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lectorIO["LatenciaLecturaMs"]);

                        datos.LatenciaEscrituraMs =
                            lectorIO["LatenciaEscrituraMs"] == DBNull.Value
                                ? null
                                : Convert.ToDecimal(
                                    lectorIO["LatenciaEscrituraMs"]);
                    }
                }
                catch (SqlException)
                {
                    // Si no hay permisos para consultar IO Stall,
                    // las demás métricas siguen disponibles.
                    datos.LatenciaLecturaMs = null;
                    datos.LatenciaEscrituraMs = null;
                }

                datos.EstadoMonitoreo = "Conectado";
                datos.UltimoChequeo = DateTime.Now;

                // Calcular porcentajes y semáforos.
                CalcularCapacityPlanning(datos);

                // Calcular puntuación de salud.
                datos.HealthScore = CalcularHealthScore(datos);
            }
            catch (Exception)
            {
                datos.EstadoMonitoreo = "Desconectado";
                datos.HealthScore = 0;
                datos.UltimoChequeo = DateTime.Now;
            }

            // Guardar resultado del monitoreo.
            var historial = new HistorialMonitoreo
            {
                IdInstancia = servidor.IdInstancia,
                Estado = datos.EstadoMonitoreo,
                FechaChequeo = datos.UltimoChequeo ?? DateTime.Now,
                HealthScore = datos.HealthScore
            };

            _context.HistorialMonitoreo.Add(historial);

            overview.Add(datos);
        }

        // Guardar los registros de las instancias monitoreadas.
        await _context.SaveChangesAsync();

        // Consultar los últimos 10 registros del historial.
        ViewBag.HistorialMonitoreo =
            await _context.HistorialMonitoreo
                .AsNoTracking()
                .Include(h => h.InstanciaServidor)
                .OrderByDescending(h => h.FechaChequeo)
                .Take(10)
                .ToListAsync();

        return View(overview);
    }

    // Calcular porcentajes y semáforos de Capacity Planning.
    private void CalcularCapacityPlanning(
        ServidorOverviewViewModel servidor)
    {
        // CPU: porcentaje de uso del proceso de SQL Server.
        servidor.EstadoCPU =
            ObtenerEstado(servidor.PorcentajeUsoCPU, 70, 85);

        // RAM: porcentaje utilizado por el sistema operativo.
        if (servidor.RAMTotalMB.HasValue &&
            servidor.RAMDisponibleMB.HasValue &&
            servidor.RAMTotalMB.Value > 0)
        {
            servidor.PorcentajeRAMUtilizada =
                ((servidor.RAMTotalMB.Value -
                  servidor.RAMDisponibleMB.Value) /
                  servidor.RAMTotalMB.Value) * 100;
        }

        servidor.EstadoRAM =
            ObtenerEstado(servidor.PorcentajeRAMUtilizada, 80, 90);

        // Almacenamiento: porcentaje utilizado en los volúmenes consultados.
        if (servidor.AlmacenamientoAsignadoMB.HasValue &&
            servidor.AlmacenamientoUtilizadoMB.HasValue &&
            servidor.AlmacenamientoAsignadoMB.Value > 0)
        {
            servidor.PorcentajeAlmacenamientoUtilizado =
                (servidor.AlmacenamientoUtilizadoMB.Value /
                 servidor.AlmacenamientoAsignadoMB.Value) * 100;
        }

        servidor.EstadoAlmacenamiento =
            ObtenerEstado(
                servidor.PorcentajeAlmacenamientoUtilizado,
                80,
                90);

        // IO: se toma el peor estado entre lectura y escritura.
        string estadoLectura =
            ObtenerEstado(servidor.LatenciaLecturaMs, 10, 20);

        string estadoEscritura =
            ObtenerEstado(servidor.LatenciaEscrituraMs, 10, 20);

        if (estadoLectura == "Sin datos" ||
            estadoEscritura == "Sin datos")
        {
            servidor.EstadoIO = "Sin datos";
        }
        else if (estadoLectura == "Rojo" ||
                 estadoEscritura == "Rojo")
        {
            servidor.EstadoIO = "Rojo";
        }
        else if (estadoLectura == "Amarillo" ||
                 estadoEscritura == "Amarillo")
        {
            servidor.EstadoIO = "Amarillo";
        }
        else
        {
            servidor.EstadoIO = "Verde";
        }
    }

    // Determinar el estado de un recurso según sus umbrales.
    private string ObtenerEstado(
        decimal? valor,
        decimal limiteAmarillo,
        decimal limiteRojo)
    {
        if (!valor.HasValue)
            return "Sin datos";

        if (valor.Value > limiteRojo)
            return "Rojo";

        if (valor.Value >= limiteAmarillo)
            return "Amarillo";

        return "Verde";
    }

    // Calcular Health Score considerando CPU, RAM y almacenamiento.
    private decimal CalcularHealthScore(
        ServidorOverviewViewModel servidor)
    {
        if (servidor.EstadoMonitoreo != "Conectado")
            return 0;

        decimal puntuacion = 0;

        // CPU: máximo 30 puntos.
        if (servidor.PorcentajeUsoCPU.HasValue)
        {
            decimal cpu = servidor.PorcentajeUsoCPU.Value;

            if (cpu <= 50)
                puntuacion += 30;
            else if (cpu <= 70)
                puntuacion += 20;
            else if (cpu <= 85)
                puntuacion += 10;
        }

        // RAM: máximo 35 puntos.
        if (servidor.RAMTotalMB.HasValue &&
            servidor.RAMDisponibleMB.HasValue &&
            servidor.RAMTotalMB.Value > 0)
        {
            decimal porcentajeRAM =
                (servidor.RAMDisponibleMB.Value /
                 servidor.RAMTotalMB.Value) * 100;

            if (porcentajeRAM >= 20)
                puntuacion += 35;
            else if (porcentajeRAM >= 10)
                puntuacion += 20;
            else if (porcentajeRAM >= 5)
                puntuacion += 10;
        }

        // Almacenamiento: máximo 35 puntos.
        if (servidor.AlmacenamientoAsignadoMB.HasValue &&
            servidor.AlmacenamientoDisponibleMB.HasValue &&
            servidor.AlmacenamientoAsignadoMB.Value > 0)
        {
            decimal porcentajeAlmacenamiento =
                (servidor.AlmacenamientoDisponibleMB.Value /
                 servidor.AlmacenamientoAsignadoMB.Value) * 100;

            if (porcentajeAlmacenamiento >= 20)
                puntuacion += 35;
            else if (porcentajeAlmacenamiento >= 10)
                puntuacion += 20;
            else if (porcentajeAlmacenamiento >= 5)
                puntuacion += 10;
        }

        return puntuacion;
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(
        Duration = 0,
        Location = ResponseCacheLocation.None,
        NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ??
                        HttpContext.TraceIdentifier
        });
    }
}
