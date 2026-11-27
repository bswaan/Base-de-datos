IF DB_ID('TiendaPrueba_U4') IS NULL
BEGIN
    CREATE DATABASE TiendaPrueba_U4;
END
GO

USE TiendaPrueba_U4;
GO

-- 1. Tablas intencionalmente sin PRIMARY KEY ni índices (Heaps)
CREATE TABLE dbo.Clientes (
    ClienteId INT NOT NULL,
    Nombre NVARCHAR(120) NOT NULL,
    Correo NVARCHAR(150) NOT NULL,
    Ciudad NVARCHAR(80) NOT NULL,
    FechaRegistro DATETIME NOT NULL DEFAULT GETDATE()
);

CREATE TABLE dbo.Productos (
    ProductoId INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Categoria NVARCHAR(80) NOT NULL,
    Precio DECIMAL(10,2) NOT NULL,
    Stock INT NOT NULL
);

CREATE TABLE dbo.Pedidos (
    PedidoId INT NOT NULL,
    ClienteId INT NOT NULL,
    ProductoId INT NOT NULL,
    Cantidad INT NOT NULL,
    Total DECIMAL(10,2) NOT NULL,
    FechaPedido DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- 2. Insertar datos de prueba
INSERT INTO dbo.Clientes (ClienteId, Nombre, Correo, Ciudad)
VALUES 
(1, 'Ana López', 'ana@correo.com', 'Tijuana'),
(2, 'Carlos Ruiz', 'carlos@correo.com', 'Rosarito'),
(3, 'María Gómez', 'maria@correo.com', 'Ensenada'),
(4, 'Luis Torres', 'luis@correo.com', 'Mexicali');

INSERT INTO dbo.Productos (ProductoId, Nombre, Categoria, Precio, Stock)
VALUES
(101, 'Laptop Pro 15', 'Computo', 24500.00, 12),
(102, 'Mouse Inalámbrico', 'Accesorios', 450.00, 50),
(103, 'Monitor 27 4K', 'Monitores', 7800.00, 8),
(104, 'Teclado Mecánico', 'Accesorios', 1350.00, 25);

INSERT INTO dbo.Pedidos (PedidoId, ClienteId, ProductoId, Cantidad, Total)
VALUES
(1001, 1, 101, 1, 24500.00),
(1002, 2, 102, 2, 900.00),
(1003, 1, 103, 1, 7800.00),
(1004, 3, 104, 3, 4050.00);
GO

-- 3. Procedimientos almacenados con malas prácticas para que el motor los detecte

-- Caso A: Uso de SELECT * y tabla sin índices
CREATE OR ALTER PROCEDURE dbo.usp_ObtenerTodosLosClientes
AS
BEGIN
    SELECT * FROM dbo.Clientes;
END
GO

-- Caso B: Búsqueda con comodín inicial (LIKE '%...') que impide usar índices (Index Scan)
CREATE OR ALTER PROCEDURE dbo.usp_BuscarProductoPorNombre
    @Texto NVARCHAR(100)
AS
BEGIN
    SELECT * 
    FROM dbo.Productos
    WHERE Nombre LIKE '%' + @Texto + '%';
END
GO

-- Caso C: JOIN entre tres tablas sin índices ni claves foráneas
CREATE OR ALTER PROCEDURE dbo.usp_ReportePedidosCompleto
AS
BEGIN
    SELECT *
    FROM dbo.Pedidos p
    INNER JOIN dbo.Clientes c ON p.ClienteId = c.ClienteId
    INNER JOIN dbo.Productos pr ON p.ProductoId = pr.ProductoId
    WHERE c.Ciudad = 'Tijuana';
END
GO

-- Caso D: Actualización masiva sin filtro WHERE
CREATE OR ALTER PROCEDURE dbo.usp_RecalcularStockGlobal
AS
BEGIN
    UPDATE dbo.Productos
    SET Stock = Stock + 0;
END
GO

-- 4. Ejecutar los procedimientos una vez para generar estadísticas reales en las DMVs de SQL Server
EXEC dbo.usp_ObtenerTodosLosClientes;
EXEC dbo.usp_BuscarProductoPorNombre @Texto = 'Pro';
EXEC dbo.usp_ReportePedidosCompleto;
GO