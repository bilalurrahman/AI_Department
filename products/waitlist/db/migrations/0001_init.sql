-- Migration 0001: initial schema.
-- Migrations are versioned, forward-only, and applied in filename order by apply-migrations.sh.
-- Each migration is idempotent where possible and recorded in SchemaVersions.

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'SchemaVersions')
BEGIN
    CREATE TABLE SchemaVersions (
        Version      NVARCHAR(50)  NOT NULL PRIMARY KEY,
        AppliedAtUtc DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
    );
END;
GO

-- Example domain table (replace with real schema per the first approved spec).
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ExampleItems')
BEGIN
    CREATE TABLE ExampleItems (
        Id         INT IDENTITY(1,1) PRIMARY KEY,
        Name       NVARCHAR(200) NOT NULL,
        CreatedUtc DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
    );
END;
GO
