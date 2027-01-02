BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102092834_PlayerHours'
)
BEGIN
    CREATE TABLE [PlayerHours] (
        [Hour] datetime2(0) NOT NULL,
        [PlayerKey] binary(16) NOT NULL,
        CONSTRAINT [PK_PlayerHours] PRIMARY KEY ([Hour], [PlayerKey])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102092834_PlayerHours'
)
BEGIN
    INSERT INTO [PlayerHours] ([Hour], [PlayerKey])
    SELECT DISTINCT DATEADD(hour, DATEDIFF(hour, '20200101', g.[StartedAt]), CAST('20200101' AS datetime2(0))), p.[PlayerKey]
    FROM [Games] g JOIN [GamePlayers] p ON p.[GameId] = g.[Id]
    WHERE p.[PlayerKey] IS NOT NULL AND g.[StartedAt] >= DATEADD(day, -90, SYSUTCDATETIME());
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102092834_PlayerHours'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102092834_PlayerHours', N'10.0.16');
END;

COMMIT;
GO

