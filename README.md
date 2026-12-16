# AccountSystem

API REST para consultar cuentas bancarias, consultar movimientos y realizar transferencias.

## Estado actual

La solución usa .NET 10, EF Core y JWT Bearer. Hay pruebas de integración de persistencia y seguridad. Aún no hay endpoints bancarios. La raíz de la API devuelve HTTP 404.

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

## JWT y Swagger en desarrollo

Desde la raíz, genera un token de una hora para el rol que quieras probar antes de iniciar la API.

```powershell
dotnet user-jwts create --project src/AccountSystem.API --scheme DevelopmentJwt --issuer dotnet-user-jwts --audience http://localhost:5248 --name admin-local --claim "accountsystem_user_id=11111111-1111-4111-8111-111111111111" --role Administrator --valid-for 1h --output token
dotnet user-jwts create --project src/AccountSystem.API --scheme DevelopmentJwt --issuer dotnet-user-jwts --audience http://localhost:5248 --name operator-local --claim "accountsystem_user_id=22222222-2222-4222-8222-222222222222" --role Operator --valid-for 1h --output token
```

La herramienta guarda la clave de firma en los secretos locales del usuario. Mantén los tokens fuera del repositorio. Si la API ya estaba en ejecución, reiníciala tras crear la primera clave.

Abre [Swagger](http://localhost:5248/swagger), pulsa **Authorize**, pega solo el token y confirma. Swagger añade el prefijo Bearer. La ruta de comprobación de identidad solo existe en las pruebas.

## Proveedor externo

Fuera de Development configura `ConnectionStrings__AccountSystem`, `Jwt__Authority` (HTTPS) y `Jwt__Audience`. El proveedor debe emitir un único `accountsystem_user_id` con un GUID válido distinto del vacío y del reservado para inicialización (`00000000-0000-0000-0000-000000000001`). BusinessAccess admite Administrator y Operator. El claim de roles predeterminado es `roles` y puede cambiarse con `Jwt__RoleClaimType`.
