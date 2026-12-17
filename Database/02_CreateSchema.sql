IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [Id] uniqueidentifier NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [IsDelete] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedById] uniqueidentifier NOT NULL,
        [CreatedDate] datetimeoffset(7) NOT NULL,
        [LastUpdatedById] uniqueidentifier NULL,
        [LastUpdatedDate] datetimeoffset(7) NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Customers_ActiveDelete] CHECK ([IsDelete] = 0 OR [IsActive] = 0),
        CONSTRAINT [CK_Customers_FirstName] CHECK (LEN([FirstName]) > 0),
        CONSTRAINT [CK_Customers_LastName] CHECK (LEN([LastName]) > 0)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE TABLE [Accounts] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [AccountNumber] varchar(20) NOT NULL,
        [Balance] decimal(18,2) NOT NULL DEFAULT 0.0,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [IsDelete] bit NOT NULL DEFAULT CAST(0 AS bit),
        [RowVersion] rowversion NOT NULL,
        [CreatedById] uniqueidentifier NOT NULL,
        [CreatedDate] datetimeoffset(7) NOT NULL,
        [LastUpdatedById] uniqueidentifier NULL,
        [LastUpdatedDate] datetimeoffset(7) NULL,
        CONSTRAINT [PK_Accounts] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Accounts_AccountNumber] CHECK (LEN([AccountNumber]) > 0),
        CONSTRAINT [CK_Accounts_ActiveDelete] CHECK ([IsDelete] = 0 OR [IsActive] = 0),
        CONSTRAINT [CK_Accounts_Balance] CHECK ([Balance] >= 0),
        CONSTRAINT [CK_Accounts_DeletedBalance] CHECK ([IsDelete] = 0 OR [Balance] = 0),
        CONSTRAINT [FK_Accounts_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE TABLE [Transfers] (
        [Id] uniqueidentifier NOT NULL,
        [SourceAccountId] uniqueidentifier NOT NULL,
        [DestinationAccountId] uniqueidentifier NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Description] nvarchar(250) NULL,
        [IdempotencyKey] uniqueidentifier NOT NULL,
        [CreatedById] uniqueidentifier NOT NULL,
        [CreatedDate] datetimeoffset(7) NOT NULL,
        CONSTRAINT [PK_Transfers] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Transfers_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [CK_Transfers_DifferentAccounts] CHECK ([SourceAccountId] <> [DestinationAccountId]),
        CONSTRAINT [FK_Transfers_Accounts_DestinationAccountId] FOREIGN KEY ([DestinationAccountId]) REFERENCES [Accounts] ([Id]),
        CONSTRAINT [FK_Transfers_Accounts_SourceAccountId] FOREIGN KEY ([SourceAccountId]) REFERENCES [Accounts] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE TABLE [Transactions] (
        [Id] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [TransferId] uniqueidentifier NOT NULL,
        [Type] tinyint NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [BalanceAfter] decimal(18,2) NOT NULL,
        [Description] nvarchar(250) NOT NULL,
        [CreatedById] uniqueidentifier NOT NULL,
        [CreatedDate] datetimeoffset(7) NOT NULL,
        CONSTRAINT [PK_Transactions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Transactions_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [CK_Transactions_BalanceAfter] CHECK ([BalanceAfter] >= 0),
        CONSTRAINT [CK_Transactions_Type] CHECK ([Type] IN (1, 2)),
        CONSTRAINT [FK_Transactions_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]),
        CONSTRAINT [FK_Transactions_Transfers_TransferId] FOREIGN KEY ([TransferId]) REFERENCES [Transfers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Accounts_CustomerId] ON [Accounts] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Accounts_AccountNumber] ON [Accounts] ([AccountNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Transactions_AccountId_CreatedDate_Id] ON [Transactions] ([AccountId], [CreatedDate] DESC, [Id] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Transactions_TransferId_AccountId] ON [Transactions] ([TransferId], [AccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Transactions_TransferId_Type] ON [Transactions] ([TransferId], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Transfers_DestinationAccountId] ON [Transfers] ([DestinationAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Transfers_SourceAccountId] ON [Transfers] ([SourceAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Transfers_CreatedById_IdempotencyKey] ON [Transfers] ([CreatedById], [IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216153542_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216153542_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    ALTER TABLE [Customers] ADD [Identification] varchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    EXEC(N'WITH Numerados AS (
        SELECT Identification, ROW_NUMBER() OVER (ORDER BY Id) AS Numero
        FROM dbo.Customers
    )
    UPDATE Numerados SET Identification = CONCAT(''CLI-'', FORMAT(Numero, ''D12'', ''en-US''));');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'Identification');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Customers] ALTER COLUMN [Identification] varchar(20) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Customers_Identification] ON [Customers] ([Identification]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    EXEC(N'ALTER TABLE [Customers] ADD CONSTRAINT [CK_Customers_Identification] CHECK (LEN(TRIM(CHAR(9) + CHAR(10) + CHAR(13) + '' '' FROM [Identification])) > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217004708_AddCustomerIdentification'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217004708_AddCustomerIdentification', N'10.0.16');
END;

COMMIT;
GO

