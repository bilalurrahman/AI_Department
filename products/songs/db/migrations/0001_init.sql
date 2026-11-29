-- Migration 0001: initial Songs schema.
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

-- Favourite songs. ONE SHARED LIST: there is no identity in the department yet, so there is no
-- owner column. Adding users later is a breaking change to this table (see spec 006).
--
-- UX_Favourites_ProviderTrackId is the real guard for "one row per track" — the application's
-- read-before-insert can lose a race (two clicks, two tabs), and the store relies on this index to
-- catch it. Do not drop it. Matches the EF model in backend/src/FavouritesDb.cs.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Favourites')
BEGIN
    CREATE TABLE Favourites (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        ProviderTrackId NVARCHAR(64)    NOT NULL,
        Title           NVARCHAR(400)   NOT NULL,
        Artist          NVARCHAR(400)   NOT NULL,
        Album           NVARCHAR(400)   NOT NULL,
        ArtworkUrl      NVARCHAR(2048)  NULL,
        AddedAt         DATETIMEOFFSET  NOT NULL DEFAULT SYSDATETIMEOFFSET()
    );

    CREATE UNIQUE INDEX UX_Favourites_ProviderTrackId ON Favourites (ProviderTrackId);
    -- The newest-first listing orders by Id DESC (identity = insertion order, and it never ties),
    -- which the clustered primary key already serves. AddedAt is stored for display, not sorting.
END;
GO
