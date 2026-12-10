-- Script incremental Unidad 5: Respaldo y recuperación (Backup & Recovery)
-- Crea la tabla de bitácora y auditoría OperacionesRespaldo en MAJ_DB

USE MAJ_DB;
GO

IF OBJECT_ID('dbo.OperacionesRespaldo', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.OperacionesRespaldo (
        IdOperacion INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdInstancia INT NOT NULL,
        AliasInstancia NVARCHAR(100) NOT NULL,
        BaseDatos NVARCHAR(128) NOT NULL,
        TipoOperacion NVARCHAR(30) NOT NULL,        -- 'Respaldo', 'Restauracion', 'Limpieza'
        TipoRespaldo NVARCHAR(30) NULL,             -- 'Completo', 'Diferencial', 'Log'
        TipoDestino NVARCHAR(20) NOT NULL,          -- 'Local', 'Remoto'
        OpcionesAplicadas NVARCHAR(250) NULL,       -- Ej. 'Compresión, Copy Only'
        RutaArchivo NVARCHAR(500) NOT NULL,
        Estado NVARCHAR(20) NOT NULL,               -- 'En ejecucion', 'Exitoso', 'Fallido'
        UsuarioSolicitante NVARCHAR(100) NOT NULL,
        FechaInicio DATETIME2 NOT NULL,
        FechaFin DATETIME2 NULL,
        TamanoMB DECIMAL(18,2) NULL,
        DetalleError NVARCHAR(MAX) NULL,
        CONSTRAINT FK_OperacionesRespaldo_InstanciasServidor
            FOREIGN KEY (IdInstancia) REFERENCES dbo.InstanciasServidor(IdInstancia)
            ON DELETE CASCADE
    );
END
GO