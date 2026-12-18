IF DB_ID('NotesDb') IS NULL CREATE DATABASE NotesDb;
GO
USE NotesDb;
GO

IF OBJECT_ID('dbo.Users') IS NULL
CREATE TABLE dbo.Users (
    Id           INT IDENTITY(1,1) PRIMARY KEY,
    Username     NVARCHAR(100) NOT NULL UNIQUE,
    PasswordHash NVARCHAR(500) NOT NULL,
    CreatedAt    DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

IF OBJECT_ID('dbo.Notes') IS NULL
CREATE TABLE dbo.Notes (
    Id        INT IDENTITY(1,1) PRIMARY KEY,
    Owner     NVARCHAR(100)  NOT NULL,
    Title     NVARCHAR(200)  NOT NULL,
    Body      NVARCHAR(MAX)  NOT NULL,
    CreatedAt DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME()
);

IF OBJECT_ID('dbo.NoteShares') IS NULL
CREATE TABLE dbo.NoteShares (
    NoteId     INT           NOT NULL REFERENCES dbo.Notes(Id) ON DELETE CASCADE,
    SharedWith NVARCHAR(100) NOT NULL,
    PRIMARY KEY (NoteId, SharedWith)
);
GO

IF OBJECT_ID('dbo.Teams') IS NULL
CREATE TABLE dbo.Teams (
    Id        INT IDENTITY(1,1) PRIMARY KEY,
    Name      NVARCHAR(100) NOT NULL,
    CreatedBy NVARCHAR(100) NOT NULL,
    LeadUsername NVARCHAR(100) NOT NULL, -- the team lead; must also be a row in TeamMembers (enforced by the app)
    CreatedAt DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

IF OBJECT_ID('dbo.TeamMembers') IS NULL
CREATE TABLE dbo.TeamMembers (
    TeamId   INT           NOT NULL REFERENCES dbo.Teams(Id) ON DELETE CASCADE,
    Username NVARCHAR(100) NOT NULL,
    JoinedAt DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    PRIMARY KEY (TeamId, Username)
);

IF OBJECT_ID('dbo.NoteTeamShares') IS NULL
CREATE TABLE dbo.NoteTeamShares (
    NoteId INT NOT NULL REFERENCES dbo.Notes(Id) ON DELETE CASCADE,
    TeamId INT NOT NULL REFERENCES dbo.Teams(Id) ON DELETE CASCADE,
    PRIMARY KEY (NoteId, TeamId)
);
GO

-- Secondary indexes. The primary keys already cover lookups by Id and by the *leading* column of a
-- composite key; these cover the queries that start from the other column.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Notes_Owner' AND object_id = OBJECT_ID('dbo.Notes'))
    CREATE INDEX IX_Notes_Owner ON dbo.Notes (Owner);                       -- "my notes"

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NoteShares_SharedWith' AND object_id = OBJECT_ID('dbo.NoteShares'))
    CREATE INDEX IX_NoteShares_SharedWith ON dbo.NoteShares (SharedWith, NoteId);   -- "notes shared with me"

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_TeamMembers_Username' AND object_id = OBJECT_ID('dbo.TeamMembers'))
    CREATE INDEX IX_TeamMembers_Username ON dbo.TeamMembers (Username, TeamId);     -- "my teams"

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NoteTeamShares_TeamId' AND object_id = OBJECT_ID('dbo.NoteTeamShares'))
    CREATE INDEX IX_NoteTeamShares_TeamId ON dbo.NoteTeamShares (TeamId, NoteId);   -- "notes shared with team X"
GO
