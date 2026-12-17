-- Solo lectura en AccountSystemDb. En DBeaver cada consulta puede ejecutarse por separado.
SELECT Id, Identification, FirstName, LastName, IsActive, IsDelete FROM dbo.Customers ORDER BY LastName, FirstName;

SELECT a.AccountNumber, c.FirstName, c.LastName, a.Balance,
       CASE WHEN a.IsDelete = 1 THEN 'Eliminada' WHEN a.IsActive = 1 THEN 'Activa' ELSE 'Inactiva' END AS Estado
FROM dbo.Accounts a JOIN dbo.Customers c ON c.Id = a.CustomerId ORDER BY a.AccountNumber;

SELECT t.CreatedDate, s.AccountNumber AS Origen, d.AccountNumber AS Destino, t.Amount, t.Description
FROM dbo.Transfers t
JOIN dbo.Accounts s ON s.Id = t.SourceAccountId
JOIN dbo.Accounts d ON d.Id = t.DestinationAccountId ORDER BY t.CreatedDate DESC;

SELECT m.TransferId, m.CreatedDate, a.AccountNumber,
       CASE m.Type WHEN 1 THEN 'Debito' WHEN 2 THEN 'Credito' END AS Movimiento, m.Amount, m.BalanceAfter
FROM dbo.Transactions m JOIN dbo.Accounts a ON a.Id = m.AccountId
ORDER BY m.CreatedDate DESC, m.TransferId, m.Type;

-- Resumen de la carga
SELECT IsActive, IsDelete, COUNT(*) AS Clientes
FROM dbo.Customers GROUP BY IsActive, IsDelete;

SELECT (SELECT COUNT(*) FROM dbo.Customers) AS Clientes, COUNT(*) AS Cuentas,
       SUM(CASE WHEN IsActive = 1 AND IsDelete = 0 THEN 1 ELSE 0 END) AS Activas,
       SUM(CASE WHEN IsActive = 0 AND IsDelete = 0 THEN 1 ELSE 0 END) AS Inactivas,
       SUM(CAST(IsDelete AS int)) AS Eliminadas,
       (SELECT COUNT(*) FROM dbo.Transfers) AS Transferencias,
       (SELECT COUNT(*) FROM dbo.Transactions) AS Movimientos, SUM(Balance) AS SaldoTotal
FROM dbo.Accounts;

SELECT a.AccountNumber, a.Balance, a.IsDelete, COUNT(m.Id) AS Movimientos,
       SUM(CASE WHEN m.Type = 1 THEN m.Amount ELSE 0 END) AS Debitos,
       SUM(CASE WHEN m.Type = 2 THEN m.Amount ELSE 0 END) AS Creditos
FROM dbo.Accounts a LEFT JOIN dbo.Transactions m ON m.AccountId = a.Id
GROUP BY a.AccountNumber, a.Balance, a.IsDelete ORDER BY Movimientos DESC, a.AccountNumber;

-- Las siguientes comprobaciones corresponden a los datos iniciales antes de nuevas operaciones.
-- Debe devolver cero filas. Se comprueban el tipo, las cuentas y los montos.
SELECT t.Id AS TransferenciaInconsistente
FROM dbo.Transfers t LEFT JOIN dbo.Transactions m ON t.Id = m.TransferId
GROUP BY t.Id
HAVING COUNT(m.Id) <> 2
    OR SUM(CASE WHEN m.Type = 1 AND m.AccountId = t.SourceAccountId AND m.Amount = t.Amount THEN 1 ELSE 0 END) <> 1
    OR SUM(CASE WHEN m.Type = 2 AND m.AccountId = t.DestinationAccountId AND m.Amount = t.Amount THEN 1 ELSE 0 END) <> 1;

-- Reconstruir el saldo de cada movimiento y el saldo final incluso para cuentas sin movimientos.
WITH Aperturas AS (
    SELECT Id, Balance, CASE WHEN AccountNumber = '0000000001' THEN 50000
        WHEN AccountNumber IN ('0000000029','0000000030') THEN 0
        ELSE 2000 + CAST(AccountNumber AS int) * 100 END AS Inicial
    FROM dbo.Accounts
), Saldos AS (
    SELECT a.Id, a.Inicial, a.Balance, m.BalanceAfter, m.Type, m.Amount,
        a.Inicial + SUM(CASE m.Type WHEN 1 THEN -m.Amount WHEN 2 THEN m.Amount ELSE 0 END)
            OVER (PARTITION BY a.Id ORDER BY m.CreatedDate, m.Id ROWS UNBOUNDED PRECEDING) AS Calculado,
        ROW_NUMBER() OVER (PARTITION BY a.Id ORDER BY m.CreatedDate DESC, m.Id DESC) AS Ultimo
    FROM Aperturas a LEFT JOIN dbo.Transactions m ON m.AccountId = a.Id
)
SELECT SUM(CASE WHEN Ultimo = 1 THEN Inicial ELSE 0 END) AS AperturaTotal,
       SUM(CASE WHEN Type = 1 THEN Amount ELSE 0 END) AS Debitos,
       SUM(CASE WHEN Type = 2 THEN Amount ELSE 0 END) AS Creditos,
       SUM(CASE WHEN Ultimo = 1 THEN Balance ELSE 0 END) AS SaldoFinal,
       SUM(CASE WHEN BalanceAfter <> Calculado THEN 1 ELSE 0 END) AS ErroresBalanceAfter,
       SUM(CASE WHEN Ultimo = 1 AND Balance <> Calculado THEN 1 ELSE 0 END) AS ErroresSaldoFinal
FROM Saldos;
