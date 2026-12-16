# AccountSystem

API REST para consultar cuentas bancarias, consultar movimientos y realizar transferencias.

## Estado actual

La solución inicial usa .NET 10 y está preparada para controladores. Aún no hay endpoints, acceso a datos ni casos de prueba. La raíz de la API devuelve HTTP 404.

## Estructura

- src/AccountSystem.API expone la API HTTP.
- src/AccountSystem.Application agrupa casos de uso y contratos.
- src/AccountSystem.Domain contiene el modelo de dominio.
- src/AccountSystem.Infrastructure implementa la persistencia.
- tests/AccountSystem.UnitTests y tests/AccountSystem.IntegrationTests alojan las pruebas xUnit.

## Ejecución local

Instala el SDK de .NET 10 y ejecuta desde la raíz del repositorio.

```powershell
dotnet restore AccountSystem.slnx
dotnet build AccountSystem.slnx --no-restore
dotnet test AccountSystem.slnx --no-build
dotnet run --project src/AccountSystem.API --launch-profile http
```

El perfil HTTP usa http://localhost:5248. Para detener la API, pulsa Ctrl+C.
