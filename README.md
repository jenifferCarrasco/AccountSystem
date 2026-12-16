# AccountSystem

API REST para consultar cuentas bancarias, consultar movimientos y realizar transferencias.

## Estado actual

La solución usa .NET 10, EF Core y JWT Bearer. La raíz de la API devuelve HTTP 404.

## Consulta de cuentas

`GET /api/accounts` requiere el rol Administrator u Operator. Devuelve las cuentas por número ascendente, con `pageNumber=1` y `pageSize=10` por defecto. El tamaño permitido es de 1 a 100.

Puedes combinar búsquedas parciales por `accountNumber` y `customerName` con `isActive=true` o `isActive=false`. Si omites el estado, se incluyen ambos. Se excluyen las cuentas y los clientes eliminados lógicamente.

Ejemplo con los datos iniciales: `GET /api/accounts?customerName=Ana%20Rosario&isActive=true`.

## Estructura

- src/AccountSystem.API expone la API HTTP.
- src/AccountSystem.Application agrupa casos de uso y contratos.
- src/AccountSystem.Domain contiene el modelo de dominio.
- src/AccountSystem.Infrastructure implementa la persistencia.
- tests/AccountSystem.UnitTests y tests/AccountSystem.IntegrationTests alojan las pruebas xUnit.

## Auditoría e historial financiero

En cada guardado con cambios, AccountDbContext usa la identidad autenticada y una sola hora UTC. Mantiene los datos de creación al actualizar. El identificador reservado de inicialización solo corresponde a scripts SQL.

Al quitar un cliente o una cuenta persistida, el contexto marca IsDelete, desactiva el registro y actualiza su auditoría. La cuenta debe tener balance cero. Las consultas normales ocultan las bajas y conservan los registros inactivos. Para leer transferencias y movimientos con sus cuentas, usa las consultas sin seguimiento del repositorio. Estas omiten únicamente el filtro SoftDelete para conservar el historial. Una consulta directa con Include o una proyección sobre una relación obligatoria filtrada puede ocultar filas por el INNER JOIN.

SaveChanges y SaveChangesAsync rechazan cambios y eliminaciones de movimientos y transferencias bajo seguimiento. ExecuteUpdate, ExecuteDelete y el SQL directo omiten ChangeTracker y estas protecciones. Restringe esos permisos en SQL Server antes de habilitar acceso externo.

## SQL Server y datos de prueba

El perfil Development usa SQL Express local con autenticación de Windows. Desde la raíz, elige **una** de las dos rutas para instalar el esquema. La API no ejecuta migraciones al arrancar.

**Migraciones de EF Core** (ruta usada en desarrollo)

```powershell
dotnet tool restore
dotnet restore AccountSystem.slnx
dotnet ef database update --project src/AccountSystem.Infrastructure --startup-project src/AccountSystem.API --context AccountDbContext -- --environment Development
```

**Scripts SQL** (alternativa para instalar sin el SDK)

```powershell
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d master -i Database/01_CreateDatabase.sql
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d AccountSystemDb -i Database/02_CreateSchema.sql
```

El segundo script actúa sobre la base seleccionada. Para regenerarlo desde las migraciones usa

```powershell
dotnet ef migrations script --idempotent -o Database/02_CreateSchema.sql --project src/AccountSystem.Infrastructure --startup-project src/AccountSystem.API --context AccountDbContext -- --environment Development
```

**Datos ficticios** (después de cualquiera de las dos rutas)

```powershell
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -f 65001 -d AccountSystemDb -i Database/03_SeedData.sql
```

En DBeaver selecciona AccountSystemDb y ejecuta el script 03 como un solo lote. Si alguna tabla de negocio ya tiene datos, la carga se omite por completo. No repara cargas parciales. El usuario reservado de inicialización es `00000000-0000-0000-0000-000000000001`.

La cuenta 1 abre con 50 000, las cuentas 29 y 30 con cero y el resto con 2 000 más 100 por su número de cuenta. El script procesa las 60 transferencias en orden cronológico y registra los saldos posteriores. Las cuentas 34 y 35 se cierran después de transferir sus fondos. Abre [VerifyData.sql](Database/VerifyData.sql) para consultar y conciliar la carga original antes de efectuar nuevas operaciones.

### Pruebas con SQL Server

Las pruebas relacionales apuntan exclusivamente a AccountSystemTestsDb en SQL Express local. En un equipo nuevo crea esa base vacía una vez y aplica el esquema generado.

```powershell
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d master -Q "IF DB_ID('AccountSystemTestsDb') IS NULL EXEC('CREATE DATABASE AccountSystemTestsDb')"
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d AccountSystemTestsDb -i Database/02_CreateSchema.sql
$env:ACCOUNT_SYSTEM_SQL_TESTS = '1'
dotnet test AccountSystem.slnx
```

Cada prueba revierte su transacción. Si la variable no vale 1, estas tres pruebas se omiten.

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
