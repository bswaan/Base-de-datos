
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;

namespace MAJ_DB.Models.Data
{
    public class MAJDBContext : DbContext
    {
        public MAJDBContext(DbContextOptions<MAJDBContext> options)
            : base(options)
        {
        }

        // Unidad 6: seguridad y auditoría
        public DbSet<Rol> Roles { get; set; }
        public DbSet<UsuarioRol> UsuarioRoles { get; set; }
        public DbSet<PermisoInstancia> PermisosInstancia { get; set; }
        public DbSet<Actividad> BitacoraActividad { get; set; }

        public DbSet<ErrorSevero> ErroresSeveros { get; set; }
        public DbSet<Notificacion> Notificaciones { get; set; }

        // Usuarios registrados en MAJ_DB
        public DbSet<Usuario> Usuarios { get; set; }

        // Instancias de SQL Server administradas
        public DbSet<InstanciaServidor> InstanciasServidor { get; set; }

        // Consultas optimizadas de la Unidad 4
        public DbSet<ConsultaOptimizada> ConsultasOptimizadas { get; set; }

        // Historial de monitoreo de las instancias
        public DbSet<HistorialMonitoreo> HistorialMonitoreo { get; set; }

        // Historial de almacenamiento
        public DbSet<HistorialAlmacenamiento> HistorialAlmacenamiento { get; set; }

        // Registro de movimientos de archivos
        public DbSet<MovimientoArchivoPendiente> MovimientosArchivosPendientes { get; set; }

        // Operaciones de respaldo, restauración y limpieza (Unidad 5)
        public DbSet<OperacionRespaldo> OperacionesRespaldo { get; set; }
    }
}
