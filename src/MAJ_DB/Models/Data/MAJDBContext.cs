
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using MAJ_DB.Models;

namespace MAJ_DB.Models.Data
{
    public class MAJDBContext : DbContext
    {
        private readonly IHttpContextAccessor? _http;

        public MAJDBContext(
            DbContextOptions<MAJDBContext> options,
            IHttpContextAccessor? http = null)
            : base(options)
        {
            _http = http;
        }

        // Solo un administrador autenticado puede consultar
        // todas las instancias sin restricciones.
        private bool VerTodo
        {
            get
            {
                var usuario = _http?.HttpContext?.User;

                return usuario?.Identity?.IsAuthenticated == true
                    && usuario.IsInRole("Administrador");
            }
        }

        // Identificador del usuario autenticado.
        // Si no existe una sesión válida, devuelve 0.
        private int IdUsuarioActual
        {
            get
            {
                var valor = _http?.HttpContext?.User?
                    .FindFirst(ClaimTypes.NameIdentifier)?.Value;

                return int.TryParse(valor, out int id) ? id : 0;
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // UNIDAD 6:
            // Un administrador autenticado puede consultar todas las instancias.
            // Los demás usuarios únicamente pueden consultar las instancias
            // que tengan asignadas y cuyo permiso de visualización esté vigente.
            // Los usuarios anónimos no pueden consultar ninguna instancia.
            modelBuilder.Entity<InstanciaServidor>()
                .HasQueryFilter(i =>
                    VerTodo ||
                    PermisosInstancia.Any(p =>
                        p.IdUsuario == IdUsuarioActual &&
                        p.IdInstancia == i.IdInstancia &&
                        p.PuedeVer &&
                        (p.FechaExpiracion == null ||
                         p.FechaExpiracion > DateTime.UtcNow)
                    )
                );

            // UNIDAD 5:
            // Las operaciones de respaldo solo son visibles cuando
            // pertenecen a una instancia que el usuario puede consultar.
            modelBuilder.Entity<OperacionRespaldo>()
                .HasQueryFilter(o =>
                    VerTodo ||
                    InstanciasServidor.Any(i =>
                        i.IdInstancia == o.IdInstancia
                    )
                );
        }

        // ==========================================
        // UNIDAD 6: SEGURIDAD Y AUDITORÍA
        // ==========================================

        public DbSet<Rol> Roles { get; set; }

        public DbSet<UsuarioRol> UsuarioRoles { get; set; }

        public DbSet<PermisoInstancia> PermisosInstancia { get; set; }

        public DbSet<Actividad> BitacoraActividad { get; set; }

        public DbSet<ErrorSevero> ErroresSeveros { get; set; }

        public DbSet<Notificacion> Notificaciones { get; set; }

        // ==========================================
        // USUARIOS
        // ==========================================

        public DbSet<Usuario> Usuarios { get; set; }

        // ==========================================
        // INSTANCIAS SQL SERVER
        // ==========================================

        public DbSet<InstanciaServidor> InstanciasServidor { get; set; }

        // ==========================================
        // UNIDAD 4: CONSULTAS OPTIMIZADAS
        // ==========================================

        public DbSet<ConsultaOptimizada> ConsultasOptimizadas { get; set; }

        // ==========================================
        // HISTORIAL DE MONITOREO
        // ==========================================

        public DbSet<HistorialMonitoreo> HistorialMonitoreo { get; set; }

        public DbSet<HistorialAlmacenamiento> HistorialAlmacenamiento { get; set; }

        // ==========================================
        // MOVIMIENTOS DE ARCHIVOS
        // ==========================================

        public DbSet<MovimientoArchivoPendiente> MovimientosArchivosPendientes { get; set; }

        // ==========================================
        // UNIDAD 5: RESPALDOS Y RESTAURACIONES
        // ==========================================

        public DbSet<OperacionRespaldo> OperacionesRespaldo { get; set; }
    }
}
