IF DB_ID('HospitalPrueba_U4') IS NULL
BEGIN
    CREATE DATABASE HospitalPrueba_U4;
END
GO

USE HospitalPrueba_U4;
GO

-- 1. Tablas sin índice clusterizado (Heaps) + 1 tabla bien indexada para contrastar
CREATE TABLE dbo.Pacientes (
    PacienteId INT NOT NULL,
    Nombre NVARCHAR(120) NOT NULL,
    CURP NVARCHAR(18) NOT NULL,
    Telefono NVARCHAR(20) NULL
);

CREATE TABLE dbo.Medicos (
    MedicoId INT NOT NULL PRIMARY KEY CLUSTERED, -- Esta SÍ tiene índice (no debe salir como Heap)
    Nombre NVARCHAR(120) NOT NULL,
    Especialidad NVARCHAR(80) NOT NULL
);

CREATE TABLE dbo.Citas (
    CitaId INT NOT NULL,
    PacienteId INT NOT NULL,
    MedicoId INT NOT NULL,
    Diagnostico NVARCHAR(250) NOT NULL,
    Costo DECIMAL(10,2) NOT NULL,
    FechaCita DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- 2. Datos de ejemplo
INSERT INTO dbo.Pacientes (PacienteId, Nombre, CURP, Telefono)
VALUES
(1, 'Sofía Mendoza', 'MEMS950412MDFR01', '6611002233'),
(2, 'Jorge Ramírez', 'RARJ881103HBCN02', '6645558899'),
(3, 'Elena Castro', 'CASE010725MDFR03', '6619994411');

INSERT INTO dbo.Medicos (MedicoId, Nombre, Especialidad)
VALUES
(10, 'Dr. Héctor Silva', 'Cardiología'),
(20, 'Dra. Paola Vega', 'Pediatría');

INSERT INTO dbo.Citas (CitaId, PacienteId, MedicoId, Diagnostico, Costo)
VALUES
(501, 1, 10, 'Control de hipertensión arterial', 950.00),
(502, 2, 20, 'Revisión general anual', 600.00),
(503, 3, 10, 'Electrocardiograma preventivo', 1400.00);
GO

-- 3. Procedimientos almacenados con distintos patrones de ineficiencia

-- Caso 1: Combinación de SELECT * + LIKE '%...' + 2 JOINs (debe sumar +60% de mejora estimada)
CREATE OR ALTER PROCEDURE dbo.usp_BuscarHistorialPorDiagnostico
    @Termino NVARCHAR(100)
AS
BEGIN
    SELECT *
    FROM dbo.Citas c
    INNER JOIN dbo.Pacientes p ON c.PacienteId = p.PacienteId
    INNER JOIN dbo.Medicos m ON c.MedicoId = m.MedicoId
    WHERE c.Diagnostico LIKE '%' + @Termino + '%';
END
GO

-- Caso 2: DELETE masivo sin cláusula WHERE (+30% de mejora estimada)
CREATE OR ALTER PROCEDURE dbo.usp_DepurarCitasAntiguas
AS
BEGIN
    DELETE FROM dbo.Citas
    -- Falta condición WHERE FechaCita < ...
END
GO

-- Caso 3: Procedimiento bien optimizado (NO debe aparecer como hallazgo)
CREATE OR ALTER PROCEDURE dbo.usp_ObtenerMedicoPorId
    @MedicoId INT
AS
BEGIN
    SELECT MedicoId, Nombre, Especialidad
    FROM dbo.Medicos
    WHERE MedicoId = @MedicoId;
END
GO