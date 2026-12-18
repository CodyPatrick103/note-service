-- Upgrades an existing NotesDb to the "team lead" model:
--   * adds Teams.LeadUsername (backfilled from the old 'owner' member)
--   * drops TeamMembers.Role
-- Fresh installs don't need this: schema.sql already creates the new shape.
-- NOTE: this script has not been run against a real database - try it on a copy first.
USE NotesDb;
GO

IF COL_LENGTH('dbo.Teams', 'LeadUsername') IS NULL
    ALTER TABLE dbo.Teams ADD LeadUsername NVARCHAR(100) NULL;
GO

-- Backfill: the old 'owner' becomes the lead; fall back to the creator.
IF COL_LENGTH('dbo.TeamMembers', 'Role') IS NOT NULL
    EXEC(N'UPDATE t SET t.LeadUsername = m.Username
           FROM dbo.Teams t
           JOIN dbo.TeamMembers m ON m.TeamId = t.Id AND m.Role = N''owner''
           WHERE t.LeadUsername IS NULL');
UPDATE dbo.Teams SET LeadUsername = CreatedBy WHERE LeadUsername IS NULL;
ALTER TABLE dbo.Teams ALTER COLUMN LeadUsername NVARCHAR(100) NOT NULL;
GO

-- Drop the Role column together with its default and check constraints.
IF COL_LENGTH('dbo.TeamMembers', 'Role') IS NOT NULL
BEGIN
    DECLARE @sql NVARCHAR(MAX) = N'';

    SELECT @sql += N'ALTER TABLE dbo.TeamMembers DROP CONSTRAINT ' + QUOTENAME(dc.name) + N'; '
    FROM sys.default_constraints dc
    JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
    WHERE dc.parent_object_id = OBJECT_ID('dbo.TeamMembers') AND c.name = 'Role';

    SELECT @sql += N'ALTER TABLE dbo.TeamMembers DROP CONSTRAINT ' + QUOTENAME(cc.name) + N'; '
    FROM sys.check_constraints cc
    JOIN sys.columns c ON c.object_id = cc.parent_object_id AND c.column_id = cc.parent_column_id
    WHERE cc.parent_object_id = OBJECT_ID('dbo.TeamMembers') AND c.name = 'Role';

    SET @sql += N'ALTER TABLE dbo.TeamMembers DROP COLUMN Role;';
    EXEC sys.sp_executesql @sql;
END
GO
