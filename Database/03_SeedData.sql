-- Ejecutar como un solo lote. Solo inicializa una base vacía.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN ('AccountSystemDb','AccountSystemTestsDb')
    THROW 50001, 'Seleccione la base de AccountSystem.', 1;

BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM dbo.Customers WITH (TABLOCKX, HOLDLOCK))
   OR EXISTS (SELECT 1 FROM dbo.Accounts)
   OR EXISTS (SELECT 1 FROM dbo.Transfers)
   OR EXISTS (SELECT 1 FROM dbo.Transactions)
BEGIN
    COMMIT;
    PRINT N'Ya existen datos. No se realizaron cambios.';
    RETURN;
END;

DECLARE @actor uniqueidentifier = '00000000-0000-0000-0000-000000000001';
DECLARE @start datetimeoffset = '2026-01-01T09:00:00+00:00';
DECLARE @names TABLE (n int PRIMARY KEY, FirstName nvarchar(100), LastName nvarchar(100));
INSERT @names VALUES
(1,N'Ana',N'Rosario'),(2,N'Bruno',N'Matos'),(3,N'Clara',N'Díaz'),(4,N'Diego',N'Pérez'),
(5,N'Elena',N'Guzmán'),(6,N'Fabio',N'Reyes'),(7,N'Gina',N'Peña'),(8,N'Hugo',N'Castro'),
(9,N'Inés',N'Mora'),(10,N'José',N'Vega'),(11,N'Karla',N'Gil'),(12,N'Luis',N'Santos'),
(13,N'Marta',N'Ruiz'),(14,N'Nicolás',N'Mejía'),(15,N'Olga',N'Cruz'),(16,N'Pablo',N'Rosario'),
(17,N'Rosa',N'Lara'),(18,N'Sara',N'Pérez'),(19,N'Tomás',N'León'),(20,N'Vera',N'Solís');

INSERT dbo.Customers (Id,Identification,FirstName,LastName,IsActive,CreatedById,CreatedDate)
SELECT CONCAT('10000000-0000-4000-8000-',FORMAT(n,'D12','en-US')),
       CONCAT('CLI-',FORMAT(n,'D12','en-US')), FirstName,LastName,
       IIF(n >= 19,0,1), @actor,@start
FROM @names;

-- La cuenta 1 concentra el historial. Las cuentas 29 y 30 abren sin fondos.
DECLARE @accounts TABLE (n int PRIMARY KEY, Id uniqueidentifier, Opening decimal(18,2));
DECLARE @i int = 1;
WHILE @i <= 35
BEGIN
    INSERT @accounts VALUES (@i,CONCAT('20000000-0000-4000-8000-',FORMAT(@i,'D12','en-US')),
        CASE WHEN @i = 1 THEN 50000 WHEN @i IN (29,30) THEN 0 ELSE 2000 + @i * 100 END);
    SET @i += 1;
END;

INSERT dbo.Accounts (Id,AccountNumber,CustomerId,Balance,IsActive,CreatedById,CreatedDate)
SELECT Id, FORMAT(n,'D10','en-US'),
       CONCAT('10000000-0000-4000-8000-',FORMAT(CASE WHEN n <= 18 THEN n
           WHEN n <= 30 THEN n - 18 WHEN n = 31 THEN 19 WHEN n = 32 THEN 20 ELSE n - 20 END,'D12','en-US')),
       Opening, IIF(n BETWEEN 31 AND 33,0,1), @actor,@start
FROM @accounts;

-- Una operación por día. Las dos últimas agotan las cuentas 34 y 35 antes de cerrarlas.
SET @i = 1;
WHILE @i <= 60
BEGIN
    DECLARE @peer int = 2 + ((@i - 1) % 25);
    DECLARE @source int = CASE WHEN @i > 58 THEN @i - 25 WHEN @i % 2 = 1 THEN 1 ELSE @peer END;
    DECLARE @target int = IIF(@source = 1,@peer,1);
    DECLARE @amount decimal(18,2) = CASE WHEN @i > 58 THEN (SELECT Opening FROM @accounts WHERE n = @source)
                                        ELSE 25.75 + @i * 3.25 END;
    DECLARE @date datetimeoffset = DATEADD(day,@i,@start);
    DECLARE @suffix varchar(12) = FORMAT(@i,'D12','en-US');
    DECLARE @transfer uniqueidentifier = CONCAT('30000000-0000-4000-8000-',@suffix);
    DECLARE @from uniqueidentifier = (SELECT Id FROM @accounts WHERE n = @source);
    DECLARE @to uniqueidentifier = (SELECT Id FROM @accounts WHERE n = @target);

    INSERT dbo.Transfers (Id,SourceAccountId,DestinationAccountId,Amount,Description,IdempotencyKey,CreatedById,CreatedDate)
    VALUES (@transfer,@from,@to,@amount,CONCAT(N'Transferencia de prueba ',@i),
            CONCAT('40000000-0000-4000-8000-',@suffix),@actor,@date);

    UPDATE dbo.Accounts
    SET Balance = Balance + IIF(Id = @from,-@amount,@amount), LastUpdatedById = @actor, LastUpdatedDate = @date
    WHERE Id IN (@from,@to);

    INSERT dbo.Transactions (Id,AccountId,TransferId,Type,Amount,BalanceAfter,Description,CreatedById,CreatedDate)
    SELECT CONCAT(IIF(Id = @from,'5','6'),'0000000-0000-4000-8000-',@suffix),
           Id,@transfer,IIF(Id = @from,1,2),@amount,Balance,
           IIF(Id = @from,N'Transferencia enviada',N'Transferencia recibida'),@actor,@date
    FROM dbo.Accounts WHERE Id IN (@from,@to);

    SET @i += 1;
END;

UPDATE dbo.Accounts SET IsActive = 0, IsDelete = 1, LastUpdatedById = @actor, LastUpdatedDate = DATEADD(day,61,@start)
WHERE Id IN (SELECT Id FROM @accounts WHERE n IN (34,35));

IF (SELECT SUM(Opening) FROM @accounts) <> (SELECT SUM(Balance) FROM dbo.Accounts)
   OR (SELECT COUNT(*) FROM dbo.Transactions) <> 120
    THROW 50002, 'Los movimientos o balances no coinciden con la carga prevista.', 1;
COMMIT;
