USE MAJ_DB;
GO

IF OBJECT_ID('dbo.ConsultasOptimizadas', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConsultasOptimizadas (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        InstanciaNombre NVARCHAR(100) NOT NULL DEFAULT 'localhost\SQLEXPRESS',
        BaseDatos NVARCHAR(100) NOT NULL,
        NombreObjeto NVARCHAR(200) NOT NULL,
        TipoObjeto NVARCHAR(50) NOT NULL, -- 'Stored Procedure', 'Query DMV'
        ConsultaOriginal NVARCHAR(MAX) NOT NULL,
        HallazgoHeuristico NVARCHAR(500) NOT NULL,
        SugerenciaOptimizacion NVARCHAR(MAX) NOT NULL,
        PorcentajeMejoraEstimada DECIMAL(5,2) NOT NULL,
        TipoMetrica NVARCHAR(100) NOT NULL DEFAULT 'Estimación heurística',
        FechaAnalisis DATETIME NOT NULL DEFAULT GETDATE()
    );
END
GO