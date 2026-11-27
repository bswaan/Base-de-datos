using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;
using System.Text.RegularExpressions;

namespace MAJ_DB.Services
{
    public class OptimizacionService
    {
        private readonly MAJDBContext _context;
        private readonly string _connectionString;

        public OptimizacionService(MAJDBContext context, IConfiguration configuration)
        {
            _context = context;
            _connectionString = configuration.GetConnectionString("ConexionMAJ_DB") 
                ?? throw new InvalidOperationException("No se encontró la cadena ConexionMAJ_DB.");
        }

        // Obtiene las bases de datos de usuario del servidor (excluyendo las del sistema)
        public async Task<List<string>> ObtenerBasesDeDatosAsync()
        {
            var bases = new List<string>();
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var cmd = new SqlCommand(
                "SELECT name FROM sys.databases WHERE database_id > 4 AND state_desc = 'ONLINE' ORDER BY name;",
                conn);

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                bases.Add(reader.GetString(0));
            }
            return bases;
        }

        // Analiza los procedimientos almacenados y tablas sin índices de la BD elegida
        public async Task<int> EjecutarAnalisisAsync(string baseDatos)
        {
            var hallazgosNuevos = new List<ConsultaOptimizada>();
            var builder = new SqlConnectionStringBuilder(_connectionString)
            {
                InitialCatalog = baseDatos
            };

            using var conn = new SqlConnection(builder.ConnectionString);
            await conn.OpenAsync();

            string instancia = conn.DataSource;

            // 1. Analizar Stored Procedures reales de la base seleccionada
            string sqlProcs = @"
                SELECT SCHEMA_NAME(p.schema_id) + '.' + p.name AS NombreObjeto,
                       m.definition AS CodigoSQL
                FROM sys.procedures p
                INNER JOIN sys.sql_modules m ON p.object_id = m.object_id
                WHERE p.is_ms_shipped = 0;";

            using (var cmd = new SqlCommand(sqlProcs, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    string nombreObj = reader.GetString(0);
                    string codigoSql = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);

                    var resultado = EvaluarHeuristicasSQL(codigoSql, nombreObj);
                    if (resultado != null)
                    {
                        hallazgosNuevos.Add(new ConsultaOptimizada
                        {
                            InstanciaNombre = instancia,
                            BaseDatos = baseDatos,
                            NombreObjeto = nombreObj,
                            TipoObjeto = "Stored Procedure",
                            ConsultaOriginal = codigoSql.Trim(),
                            HallazgoHeuristico = resultado.Value.Hallazgo,
                            SugerenciaOptimizacion = resultado.Value.Sugerencia,
                            PorcentajeMejoraEstimada = resultado.Value.Porcentaje,
                            TipoMetrica = "Estimación heurística (análisis estático)",
                            FechaAnalisis = DateTime.Now
                        });
                    }
                }
            }

            // 2. Detectar tablas sin índice clusterizado (Heaps) que provocan Table Scans
            string sqlHeaps = @"
                SELECT SCHEMA_NAME(t.schema_id) + '.' + t.name AS TablaNombre
                FROM sys.tables t
                INNER JOIN sys.indexes i ON t.object_id = i.object_id
                WHERE i.type = 0 AND t.is_ms_shipped = 0;";

            using (var cmdHeaps = new SqlCommand(sqlHeaps, conn))
            using (var readerHeaps = await cmdHeaps.ExecuteReaderAsync())
            {
                while (await readerHeaps.ReadAsync())
                {
                    string tabla = readerHeaps.GetString(0);
                    hallazgosNuevos.Add(new ConsultaOptimizada
                    {
                        InstanciaNombre = instancia,
                        BaseDatos = baseDatos,
                        NombreObjeto = $"Tabla Heap: {tabla}",
                        TipoObjeto = "Estructura de Tabla",
                        ConsultaOriginal = $"SELECT * FROM {tabla} -- Escaneo completo de tabla (Table Scan)",
                        HallazgoHeuristico = "La tabla no posee índice clusterizado (Heap), lo que fuerza lecturas secuenciales completas.",
                        SugerenciaOptimizacion = $"ALTER TABLE {tabla} ADD CONSTRAINT PK_{tabla.Replace(".", "_")} PRIMARY KEY CLUSTERED (Id);",
                        PorcentajeMejoraEstimada = 35.00m,
                        TipoMetrica = "Estimación heurística (estructura)",
                        FechaAnalisis = DateTime.Now
                    });
                }
            }

            if (hallazgosNuevos.Count > 0)
            {
                // Limpiar análisis previos de esa misma BD para evitar duplicados al re-analizar
                var previos = _context.ConsultasOptimizadas.Where(c => c.BaseDatos == baseDatos);
                _context.ConsultasOptimizadas.RemoveRange(previos);

                await _context.ConsultasOptimizadas.AddRangeAsync(hallazgosNuevos);
                await _context.SaveChangesAsync();
            }

            return hallazgosNuevos.Count;
        }

        private (string Hallazgo, string Sugerencia, decimal Porcentaje)? EvaluarHeuristicasSQL(string sql, string nombreObjeto)
        {
            if (string.IsNullOrWhiteSpace(sql)) return null;

            string upperSql = sql.ToUpperInvariant();
            var problemas = new List<string>();
            var recomendaciones = new List<string>();
            decimal mejora = 0m;

            // Regla 1: Uso de SELECT *
            if (Regex.IsMatch(upperSql, @"SELECT\s+\*"))
            {
                problemas.Add("Uso de SELECT * recupera columnas innecesarias y aumenta I/O.");
                recomendaciones.Add("-- Reemplazar SELECT * especificando únicamente las columnas requeridas.");
                mejora += 15m;
            }

            // Regla 2: Comodín inicial en LIKE '%...'
            if (Regex.IsMatch(upperSql, @"LIKE\s+['""]%"))
            {
                problemas.Add("Filtro LIKE con comodín inicial ('%...') invalida el uso de índices (Index Seek).");
                recomendaciones.Add("-- Evitar '%' al inicio del patrón (usar 'texto%') o implementar índice Full-Text.");
                mejora += 25m;
            }

            // Regla 3: UPDATE o DELETE sin cláusula WHERE
            if ((upperSql.Contains("UPDATE ") || upperSql.Contains("DELETE ")) && !upperSql.Contains("WHERE "))
            {
                problemas.Add("Sentencia UPDATE/DELETE sin cláusula WHERE afecta toda la tabla y bloquea registros.");
                recomendaciones.Add("-- Agregar condición WHERE acotada por llave primaria o índice.");
                mejora += 30m;
            }

            // Regla 4: Múltiples INNER JOIN sin sugerencia de índice
            int cantidadJoins = Regex.Matches(upperSql, @"\bJOIN\b").Count;
            if (cantidadJoins >= 2)
            {
                problemas.Add($"Consulta con {cantidadJoins} operaciones JOIN; requiere índices en llaves foráneas.");
                recomendaciones.Add("-- Verificar creación de índices NONCLUSTERED en las columnas de cruce (ON).");
                mejora += 20m;
            }

            if (problemas.Count == 0) return null;

            return (
                string.Join(" ", problemas),
                string.Join("\n", recomendaciones),
                Math.Min(mejora, 85m)
            );
        }
    }
}