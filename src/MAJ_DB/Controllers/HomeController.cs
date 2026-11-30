
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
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
                        almacenamiento.CapacidadGB,
                        almacenamiento.DisponibleGB,
                        almacenamiento.UtilizadoGB
                    FROM sys.dm_os_sys_info si
                    CROSS JOIN sys.dm_os_sys_memory sm
                    CROSS JOIN sys.dm_os_process_memory pm
                    CROSS JOIN sys.dm_os_host_info hi
                    OUTER APPLY (
                        SELECT
                            SUM(v.total_bytes) / 1073741824.0 AS CapacidadGB,
                            SUM(v.available_bytes) / 1073741824.0 AS DisponibleGB,
                            SUM(v.total_bytes - v.available_bytes) / 1073741824.0 AS UtilizadoGB
                        FROM (
                            SELECT DISTINCT
                                vs.volume_mount_point,
                                vs.total_bytes,
                                vs.available_bytes
                            FROM sys.master_files mf
                            CROSS APPLY sys.dm_os_volume_stats(
                                mf.database_id,
                                mf.file_id
                            ) vs
                        ) v
                    ) almacenamiento;";

                using var comando = new SqlCommand(consulta, conexion);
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
                        Convert.ToInt32(lector["ProcesadoresLogicos"]);

                    datos.PlanificadoresCPU =
                        Convert.ToInt32(lector["PlanificadoresCPU"]);

                    datos.RAMTotalMB =
                        Convert.ToDecimal(lector["RAMTotalMB"]);

                    datos.RAMDisponibleMB =
                        Convert.ToDecimal(lector["RAMDisponibleMB"]);

                    datos.RAMUtilizadaSQLServerMB =
                        Convert.ToDecimal(lector["RAMUtilizadaSQLServerMB"]);

                    datos.AlmacenamientoAsignadoMB =
                        lector["CapacidadGB"] == DBNull.Value
                            ? null
                            : Convert.ToDecimal(lector["CapacidadGB"]) * 1024;

                    datos.AlmacenamientoDisponibleMB =
                        lector["DisponibleGB"] == DBNull.Value
                            ? null
                            : Convert.ToDecimal(lector["DisponibleGB"]) * 1024;

                    datos.AlmacenamientoUtilizadoMB =
                        lector["UtilizadoGB"] == DBNull.Value
                            ? null
                            : Convert.ToDecimal(lector["UtilizadoGB"]) * 1024;
                }

                datos.EstadoMonitoreo = "Conectado";
                datos.UltimoChequeo = DateTime.Now;

                // Calcular la puntuación de salud del servidor.
                datos.HealthScore = CalcularHealthScore(datos);
            }
            catch (Exception)
            {
                datos.EstadoMonitoreo = "Desconectado";
                datos.HealthScore = 0;
            }

            overview.Add(datos);
        }

        return View(overview);
    }

    private decimal CalcularHealthScore(
        ServidorOverviewViewModel servidor)
    {
        if (servidor.EstadoMonitoreo != "Conectado")
            return 0;

        decimal puntuacion = 40;

        // Evaluar memoria RAM disponible.
        if (servidor.RAMTotalMB.HasValue &&
            servidor.RAMDisponibleMB.HasValue &&
            servidor.RAMTotalMB.Value > 0)
        {
            decimal porcentajeRAM =
                (servidor.RAMDisponibleMB.Value /
                 servidor.RAMTotalMB.Value) * 100;

            if (porcentajeRAM >= 20)
                puntuacion += 30;
            else if (porcentajeRAM >= 10)
                puntuacion += 20;
            else if (porcentajeRAM >= 5)
                puntuacion += 10;
        }
        else
        {
            return 0;
        }

        // Evaluar almacenamiento disponible.
        if (servidor.AlmacenamientoAsignadoMB.HasValue &&
            servidor.AlmacenamientoDisponibleMB.HasValue &&
            servidor.AlmacenamientoAsignadoMB.Value > 0)
        {
            decimal porcentajeAlmacenamiento =
                (servidor.AlmacenamientoDisponibleMB.Value /
                 servidor.AlmacenamientoAsignadoMB.Value) * 100;

            if (porcentajeAlmacenamiento >= 20)
                puntuacion += 30;
            else if (porcentajeAlmacenamiento >= 10)
                puntuacion += 20;
            else if (porcentajeAlmacenamiento >= 5)
                puntuacion += 10;
        }
        else
        {
            return 0;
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
