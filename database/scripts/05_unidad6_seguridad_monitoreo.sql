USE MAJ_DB;
GO

IF OBJECT_ID('dbo.Roles') IS NULL
CREATE TABLE dbo.Roles (
    IdRol INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Nombre NVARCHAR(50) NOT NULL UNIQUE
);
GO

INSERT INTO dbo.Roles (Nombre)
SELECT v.Nombre FROM (VALUES (N'Administrador'), (N'Usuario')) v(Nombre)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.Nombre = v.Nombre);
GO

IF OBJECT_ID('dbo.UsuarioRoles') IS NULL
CREATE TABLE dbo.UsuarioRoles (
    IdUsuario INT NOT NULL REFERENCES dbo.Usuarios(IdUsuario) ON DELETE CASCADE,
    IdRol INT NOT NULL REFERENCES dbo.Roles(IdRol),
    FechaExpiracion DATETIME2 NULL,
    PRIMARY KEY (IdUsuario, IdRol)
);
GO

IF OBJECT_ID('dbo.PermisosInstancia') IS NULL
CREATE TABLE dbo.PermisosInstancia (
    IdUsuario INT NOT NULL REFERENCES dbo.Usuarios(IdUsuario) ON DELETE CASCADE,
    IdInstancia INT NOT NULL REFERENCES dbo.InstanciasServidor(IdInstancia) ON DELETE CASCADE,
    PuedeVer BIT NOT NULL DEFAULT 1,
    PuedeAdministrar BIT NOT NULL DEFAULT 0,
    FechaExpiracion DATETIME2 NULL,
    PRIMARY KEY (IdUsuario, IdInstancia)
);
GO

IF OBJECT_ID('dbo.BitacoraActividad') IS NULL
CREATE TABLE dbo.BitacoraActividad (
    IdActividad BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdUsuario INT NULL REFERENCES dbo.Usuarios(IdUsuario) ON DELETE SET NULL,
    Usuario NVARCHAR(150) NOT NULL,
    Accion NVARCHAR(100) NOT NULL,
    Detalle NVARCHAR(MAX) NULL,
    Fecha DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

IF OBJECT_ID('dbo.ErroresSeveros') IS NULL
CREATE TABLE dbo.ErroresSeveros (
    IdError BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdInstancia INT NOT NULL REFERENCES dbo.InstanciasServidor(IdInstancia) ON DELETE CASCADE,
    Origen NVARCHAR(128) NOT NULL,
    NumeroError INT NULL,
    Severidad INT NULL,
    NombreBaseDatos NVARCHAR(128) NULL,
    NombreObjeto NVARCHAR(256) NULL,
    Mensaje NVARCHAR(MAX) NOT NULL,
    FechaError DATETIME2 NOT NULL
);
GO

-- Notificaciones por usuario, para el contador de no leidas
IF OBJECT_ID('dbo.Notificaciones') IS NULL
CREATE TABLE dbo.Notificaciones (
    IdNotificacion BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdUsuario INT NOT NULL REFERENCES dbo.Usuarios(IdUsuario) ON DELETE CASCADE,
    IdError BIGINT NULL REFERENCES dbo.ErroresSeveros(IdError) ON DELETE CASCADE,
    Titulo NVARCHAR(200) NOT NULL,
    Leida BIT NOT NULL DEFAULT 0,
    Fecha DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

-- Si todavia no hay administrador, lo sera el primer usuario registrado
INSERT INTO dbo.UsuarioRoles (IdUsuario, IdRol)
SELECT TOP (1) u.IdUsuario, r.IdRol
FROM dbo.Usuarios u CROSS JOIN dbo.Roles r
WHERE r.Nombre = N'Administrador' AND u.Activo = 1
  AND NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles x WHERE x.IdRol = r.IdRol)
  AND NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles y WHERE y.IdUsuario = u.IdUsuario)
ORDER BY u.IdUsuario;
GO
