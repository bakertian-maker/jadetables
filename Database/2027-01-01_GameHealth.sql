BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101155844_GameHealth'
)
BEGIN
    CREATE TABLE [GameFaults] (
        [Id] bigint NOT NULL IDENTITY,
        [At] datetime2(0) NOT NULL,
        [Kind] tinyint NOT NULL,
        [Game] varchar(30) NULL,
        [RoomCode] char(5) NULL,
        [Message] nvarchar(400) NOT NULL,
        [Detail] nvarchar(4000) NULL,
        CONSTRAINT [PK_GameFaults] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101155844_GameHealth'
)
BEGIN
    CREATE TABLE [PlayedGames] (
        [Id] uniqueidentifier NOT NULL,
        [Game] varchar(30) NOT NULL,
        [RoomCode] char(5) NOT NULL,
        [Mode] varchar(12) NOT NULL,
        [Level] varchar(20) NULL,
        [People] tinyint NOT NULL,
        [StartedAt] datetime2(0) NOT NULL,
        [EndedAt] datetime2(0) NULL,
        [Ending] tinyint NOT NULL,
        [Faults] int NOT NULL,
        CONSTRAINT [PK_PlayedGames] PRIMARY KEY NONCLUSTERED ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101155844_GameHealth'
)
BEGIN
    CREATE INDEX [IX_GameFaults_At] ON [GameFaults] ([At]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101155844_GameHealth'
)
BEGIN
    CREATE CLUSTERED INDEX [IX_PlayedGames_StartedAt] ON [PlayedGames] ([StartedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270101155844_GameHealth'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270101155844_GameHealth', N'10.0.16');
END;

COMMIT;
GO

