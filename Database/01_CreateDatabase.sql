-- Ejecutar en master, fuera de una transacción.
IF DB_ID(N'AccountSystemDb') IS NULL
    EXEC(N'CREATE DATABASE [AccountSystemDb]');
GO
