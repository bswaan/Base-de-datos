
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

        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<ConsultaOptimizada> ConsultasOptimizadas { get; set; }
    }
}
