
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models;
using MAJ_DB.Models.Data;

namespace MAJ_DB.Services
{
    public class OptimizacionService
    {
        private readonly MAJDBContext _context;
        private readonly string _connectionStringBase;

        public OptimizacionService(
            MAJDBContext context,
            IConfiguration configuration)
        {
            _context = context;

            _connectionStringBase =
                configuration.GetConnectionString("ConexionMAJ_DB")
                ?? throw new InvalidOperationException(
                    "No se encontró la cadena de conexión.");
        }

        public async Task<List<string>> ObtenerBasesDeDatosAsync()
        {
            var bases = new List<string>();

            await using var conn =
                new SqlConnection(_connectionStringBase);

            await conn.OpenAsync();

            const string sql = @"
                SELECT name
                FROM sys.databases
                WHERE database_id > 4
                  AND state_desc = 'ONLINE'
                ORDER BY name;";

            await using var cmd = new SqlCommand(sql, conn);
            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                bases.Add(reader.GetString(0));
            }

            return bases;
        }

        public async Task<(int TotalAnalizados, int ConHallazgos)>
            EjecutarAnalisisAsync(string baseDatos)
        {
            if (string.IsNullOrWhiteSpace(baseDatos) ||
                !Regex.IsMatch(baseDatos.Trim(), @"^[a-zA-Z0-9_\-\.]+$"))
            {
                throw new ArgumentException(
                    "El nombre de la base de datos contiene caracteres no permitidos.");
            }

            // Validar que la base de datos exista en el servidor.
            var basesValidas = await ObtenerBasesDeDatosAsync();

            var bdConfirmada = basesValidas.FirstOrDefault(
                b => b.Equals(
                    baseDatos.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException(
                    "La base de datos seleccionada no existe o no está disponible.");

            var builder =
                new SqlConnectionStringBuilder(_connectionStringBase)
                {
                    InitialCatalog = bdConfirmada,
                    ConnectTimeout = 10
                };

            var hallazgosNuevos = new List<ConsultaOptimizada>();

            int totalObjetosRevisados = 0;

            await using var conn =
                new SqlConnection(builder.ConnectionString);

            await conn.OpenAsync();

            // Obtener el nombre de la instancia SQL Server.
            string instancia = conn.DataSource;

            // 1. Analizar procedimientos almacenados.
            const string sqlProcs = @"
                SELECT
                    SCHEMA_NAME(p.schema_id) + '.' + p.name AS NombreSP,
                    m.definition
                FROM sys.procedures p
                INNER JOIN sys.sql_modules m
                    ON p.object_id = m.object_id
                WHERE p.is_ms_shipped = 0
                  AND m.definition IS NOT NULL;";

            await using (var cmd = new SqlCommand(sqlProcs, conn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    totalObjetosRevisados++;

                    string nombreSp = reader.GetString(0);
                    string definicion = reader.GetString(1);

                    hallazgosNuevos.Add(
                        EvaluarProcedimiento(
                            instancia,
                            bdConfirmada,
                            nombreSp,
                            definicion));
                }
            }

            // 2. Analizar tablas sin índice clusterizado (Heaps).
            const string sqlHeaps = @"
                SELECT
                    SCHEMA_NAME(t.schema_id) + '.' + t.name AS NombreTabla
                FROM sys.tables t
                INNER JOIN sys.indexes i
                    ON t.object_id = i.object_id
                WHERE t.is_ms_shipped = 0
                  AND i.index_id = 0;";

            await using (var cmd = new SqlCommand(sqlHeaps, conn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    totalObjetosRevisados++;

                    string tabla = reader.GetString(0);

                    hallazgosNuevos.Add(new ConsultaOptimizada
                    {
                        InstanciaNombre = instancia,
                        BaseDatos = bdConfirmada,
                        NombreObjeto = $"Tabla Heap: {tabla}",
                        TipoObjeto = "Estructura de Tabla",
                        ConsultaOriginal =
                            $"SELECT * FROM {tabla} -- Lectura secuencial completa (Table Scan)",
                        HallazgoHeuristico =
                            "La tabla carece de índice clusterizado (Heap), obligando al motor a realizar escaneos completos.",
                        SugerenciaOptimizacion =
                            $"-- Definir llave primaria o índice clusterizado en la columna clave:\n" +
                            $"-- Verificar primero que la columna Id exista y sea adecuada.\n" +
                            $"ALTER TABLE {tabla} ADD CONSTRAINT PK_{tabla.Replace(".", "_")} PRIMARY KEY CLUSTERED (Id);",
                        PorcentajeMejoraEstimada = 35m,
                        TipoMetrica = "Estimado (Heurística estructural)",
                        FechaAnalisis = DateTime.Now
                    });
                }
            }

            // 3. Analizar estadísticas desactualizadas (> 30 días).
            const string sqlStats = @"
                SELECT DISTINCT
                    SCHEMA_NAME(t.schema_id) + '.' + t.name AS NombreTabla,
                    s.name AS NombreEstadistica,
                    STATS_DATE(s.object_id, s.stats_id) AS UltimaActualizacion
                FROM sys.tables t
                INNER JOIN sys.stats s
                    ON t.object_id = s.object_id
                WHERE t.is_ms_shipped = 0
                  AND STATS_DATE(s.object_id, s.stats_id) IS NOT NULL
                  AND DATEDIFF(
                        DAY,
                        STATS_DATE(s.object_id, s.stats_id),
                        GETDATE()
                      ) > 30;";

            await using (var cmd = new SqlCommand(sqlStats, conn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    totalObjetosRevisados++;

                    string tabla = reader.GetString(0);
                    string stat = reader.GetString(1);
                    DateTime fechaStat = reader.GetDateTime(2);

                    hallazgosNuevos.Add(new ConsultaOptimizada
                    {
                        InstanciaNombre = instancia,
                        BaseDatos = bdConfirmada,
                        NombreObjeto = $"Estadísticas: {tabla} ({stat})",
                        TipoObjeto = "Estadísticas de Índice",
                        ConsultaOriginal =
                            $"-- Última actualización de estadísticas: {fechaStat:dd/MM/yyyy}",
                        HallazgoHeuristico =
                            $"Las estadísticas '{stat}' tienen más de 30 días sin actualizarse, lo que puede inducir planes de ejecución subóptimos.",
                        SugerenciaOptimizacion =
                            $"UPDATE STATISTICS {tabla} [{stat}] WITH FULLSCAN;",
                        PorcentajeMejoraEstimada = 20m,
                        TipoMetrica = "Estimado (Heurística de estadísticas)",
                        FechaAnalisis = DateTime.Now
                    });
                }
            }

            // 4. Limpiar resultados anteriores de la misma base de datos.
            var previos = _context.ConsultasOptimizadas
                .Where(c => c.BaseDatos == bdConfirmada);

            _context.ConsultasOptimizadas.RemoveRange(previos);

            // 5. Guardar los resultados nuevos, si existen.
            if (hallazgosNuevos.Any())
            {
                await _context.ConsultasOptimizadas
                    .AddRangeAsync(hallazgosNuevos);
            }

            // Guardar también cuando no hay resultados nuevos,
            // para que la eliminación de registros anteriores se aplique.
            await _context.SaveChangesAsync();

            int conHallazgos = hallazgosNuevos.Count(
                h => h.PorcentajeMejoraEstimada > 0);

            return (totalObjetosRevisados, conHallazgos);
        }

        private static ConsultaOptimizada EvaluarProcedimiento(
            string instancia,
            string baseDatos,
            string nombreSp,
            string sql)
        {
            var problemas = new List<string>();
            var recomendaciones = new List<string>();

            decimal mejora = 0m;

            // Regla 1: Uso de SELECT *.
            if (Regex.IsMatch(
                sql,
                @"SELECT\s+\*",
                RegexOptions.IgnoreCase))
            {
                problemas.Add(
                    "Uso de SELECT * (recupera columnas innecesarias y aumenta I/O).");

                recomendaciones.Add(
                    "Reemplazar SELECT * por los nombres explícitos de las columnas requeridas.");

                mejora += 25m;
            }

            // Regla 2: Comodín inicial en LIKE.
            if (Regex.IsMatch(
                    sql,
                    @"LIKE\s+N?'%",
                    RegexOptions.IgnoreCase) ||
                Regex.IsMatch(
                    sql,
                    @"LIKE\s+'%'\s*\+",
                    RegexOptions.IgnoreCase))
            {
                problemas.Add(
                    "Filtro LIKE con comodín inicial ('%...') que impide usar índices (Index Seek).");

                recomendaciones.Add(
                    "Evitar '%' al inicio o implementar índice Full-Text Search.");

                mejora += 20m;
            }

            // Regla 3: UPDATE o DELETE sin WHERE.
            if (Regex.IsMatch(
                sql,
                @"\b(UPDATE|DELETE)\b(?![\s\S]*\bWHERE\b)",
                RegexOptions.IgnoreCase))
            {
                problemas.Add(
                    "Sentencia UPDATE/DELETE sin cláusula WHERE explícita.");

                recomendaciones.Add(
                    "Agregar una cláusula WHERE indexada para acotar el bloqueo de filas.");

                mejora += 30m;
            }

            // Regla 4: Múltiples operaciones JOIN.
            int conteoJoins = Regex.Matches(
                sql,
                @"\bJOIN\b",
                RegexOptions.IgnoreCase).Count;

            if (conteoJoins >= 2)
            {
                problemas.Add(
                    $"Múltiples operaciones JOIN ({conteoJoins}) que requieren índices en llaves foráneas.");

                recomendaciones.Add(
                    "Verificar índices NONCLUSTERED en las columnas de unión (FK).");

                mejora += 15m;
            }

            // Si no existen hallazgos.
            if (problemas.Count == 0)
            {
                return new ConsultaOptimizada
                {
                    InstanciaNombre = instancia,
                    BaseDatos = baseDatos,
                    NombreObjeto = nombreSp,
                    TipoObjeto = "Stored Procedure",
                    ConsultaOriginal = sql.Trim(),
                    HallazgoHeuristico =
                        "Sin hallazgos heurísticos críticos detectados en la definición del procedimiento.",
                    SugerenciaOptimizacion =
                        "-- No se requieren cambios estructurales bajo las reglas heurísticas actuales.",
                    PorcentajeMejoraEstimada = 0m,
                    TipoMetrica = "No disponible (Sin hallazgos)",
                    FechaAnalisis = DateTime.Now
                };
            }

            if (mejora > 85m)
            {
                mejora = 85m;
            }

            return new ConsultaOptimizada
            {
                InstanciaNombre = instancia,
                BaseDatos = baseDatos,
                NombreObjeto = nombreSp,
                TipoObjeto = "Stored Procedure",
                ConsultaOriginal = sql.Trim(),
                HallazgoHeuristico = string.Join(" ", problemas),
                SugerenciaOptimizacion = string.Join(
                    "\n",
                    recomendaciones.Select(r => $"-- {r}")),
                PorcentajeMejoraEstimada = mejora,
                TipoMetrica = "Estimado (Heurística SQL)",
                FechaAnalisis = DateTime.Now
            };
        }
    }
}
