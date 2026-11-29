-- Migration 0001: initial Waitlist schema.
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

-- Waitlist entries. NormalizedEmail (upper-invariant, set by the app) backs the case-insensitive
-- idempotency index so it does not depend on the database collation. Code is the public, position-
-- derived referral code. Matches the EF model in backend/src/WaitlistDb.cs.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'WaitlistEntries')
BEGIN
    CREATE TABLE WaitlistEntries (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        Email           NVARCHAR(320) NOT NULL,
        NormalizedEmail NVARCHAR(320) NOT NULL,
        Position        INT           NOT NULL,
        Code            NVARCHAR(32)  NOT NULL,
        Referrals       INT           NOT NULL DEFAULT 0,
        CreatedUtc      DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_WaitlistEntries_NormalizedEmail ON WaitlistEntries (NormalizedEmail);
    CREATE UNIQUE INDEX UX_WaitlistEntries_Code            ON WaitlistEntries (Code);
END;
GO
