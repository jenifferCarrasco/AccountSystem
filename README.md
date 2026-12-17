# AccountSystem

API REST para consultar clientes, cuentas y movimientos, y transferir fondos entre cuentas. SQL Server se ejecuta fuera del contenedor.

**Tecnologías** · C#, .NET 10, ASP.NET Core, Entity Framework Core, SQL Server, MediatR, FluentValidation, Mapster, JWT, Swagger, Docker, xUnit y Coverlet.

**Arquitectura** · En `src/`, API expone los endpoints, Application organiza consultas y comandos, Domain define las entidades e Infrastructure implementa la persistencia. Las pruebas unitarias y de integración están en `tests/`.

## Requisitos

- SQL Server (probado en 2022 Express) y un cliente SQL compatible con `GO`.
- SDK de .NET 10 estable, también para generar el JWT de desarrollo cuando uses Docker.
- Para la opción Docker, un motor de contenedores Linux en ejecución.

Ejecuta los comandos en PowerShell desde la raíz del repositorio.

```powershell
git clone --branch developer https://github.com/jenifferCarrasco/AccountSystem.git
Set-Location AccountSystem
```

## 1. Crear la base de datos

Conéctate a tu propia instancia con permisos de instalación. Ejecuta estos scripts en orden.

| Base seleccionada | Script | Resultado |
|---|---|---|
| `master` | [01_CreateDatabase.sql](Database/01_CreateDatabase.sql) | Crea `AccountSystemDb` si no existe. |
| `AccountSystemDb` | [02_CreateSchema.sql](Database/02_CreateSchema.sql) | Aplica el esquema y registra las migraciones. |
| `AccountSystemDb` | [03_SeedData.sql](Database/03_SeedData.sql) | Carga datos ficticios en un solo lote si las cuatro tablas están vacías. |
| `AccountSystemDb` | [VerifyData.sql](Database/VerifyData.sql) | Opcional. Comprueba saldos y movimientos sin modificar datos. |

Una instalación nueva contiene 20 clientes, 35 cuentas, 60 transferencias y 120 movimientos. Los scripts no crean credenciales. La API necesita lectura en las cuatro tablas, inserción en `Transfers` y `Transactions` y actualización de `Balance`, `LastUpdatedById` y `LastUpdatedDate` en `Accounts`.

## 2. Generar un JWT de desarrollo

En el equipo anfitrión, elige **uno** de estos comandos. El token dura una hora. Copia el resultado para Swagger y conserva la clave en User Secrets.

```powershell
# Administrator
dotnet user-jwts create --project src/AccountSystem.API --scheme DevelopmentJwt --issuer dotnet-user-jwts --audience http://localhost:5248 --name admin-local --claim "accountsystem_user_id=11111111-1111-4111-8111-111111111111" --role Administrator --valid-for 1h --output token

# Operator
dotnet user-jwts create --project src/AccountSystem.API --scheme DevelopmentJwt --issuer dotnet-user-jwts --audience http://localhost:5248 --name operator-local --claim "accountsystem_user_id=22222222-2222-4222-8222-222222222222" --role Operator --valid-for 1h --output token
```

## 3. Ejecutar la API

Elige una de las dos opciones. En ambas, abre Swagger, pulsa **Authorize**, pega solo el JWT sin el prefijo `Bearer` y confirma. Usa **Try it out** y **Execute** para enviar solicitudes. Swagger está disponible en Development.

### Opción A · Local

El perfil `http` usa `localhost\SQLEXPRESS` y autenticación de Windows. Si coincide con tu entorno, omite este paso. Para otra instancia, define la conexión en la misma terminal con tu servidor, puerto y credenciales. Puedes usar `Integrated Security=True` en lugar de usuario y contraseña si utilizas autenticación de Windows.

```powershell
$env:ConnectionStrings__AccountSystem = 'Server=YOUR_SERVER,1433;Database=AccountSystemDb;User Id=YOUR_SQL_USER;Password=YOUR_SQL_PASSWORD;Encrypt=True;TrustServerCertificate=True'
```

```powershell
dotnet restore AccountSystem.slnx
dotnet run --project src/AccountSystem.API --launch-profile http
```

Abre [Swagger local](http://localhost:5248/swagger/index.html). Detén la API con Ctrl+C.

### Opción B · Docker

Comprueba que `docker version` muestre Server. Crea el archivo local una sola vez.

```powershell
Copy-Item .env.example .env
```

Edita `ConnectionStrings__AccountSystem` en `.env`. SQL Server debe aceptar conexiones TCP y el login SQL debe tener acceso a la base. Sustituye el puerto de ejemplo `1433` por el puerto real y usa tus propias credenciales.

- Con Docker Desktop y SQL Server en el anfitrión, usa `host.docker.internal`. En Linux puedes añadir `--add-host=host.docker.internal:host-gateway` a `docker run`.
- Para un servidor remoto usa su DNS o IP. Dentro del contenedor, `localhost` apunta al propio contenedor.
- Mantén la audiencia `http://localhost:5248` del paso 2 aunque publiques la API en el puerto 8080. El contenedor lee la clave desde el archivo de desarrollo montado en modo de solo lectura. Usa un perfil sin otros secretos en ese archivo.

```powershell
$id = 'AccountSystem.API-92e4554b-85f0-49d3-843e-7bf6089f2cad'
$dir = if ($env:APPDATA) { "$env:APPDATA/Microsoft/UserSecrets" } else { "$HOME/.microsoft/usersecrets" }
$secret = (Resolve-Path "$dir/$id/secrets.json" -ErrorAction Stop).Path

docker build -t accountsystem-api .
docker run -d --name accountsystem-api `
  -p 127.0.0.1:8080:8080 `
  --env-file .env `
  --mount "type=bind,source=$secret,target=/home/app/.microsoft/usersecrets/$id/secrets.json,readonly" `
  accountsystem-api
docker logs accountsystem-api
```

Abre [Swagger en Docker](http://localhost:8080/swagger/index.html). Si el montaje falla en Linux, comprueba que el usuario del contenedor pueda leer el archivo. Para detener y retirar el contenedor ejecuta ambos comandos.

```powershell
docker stop accountsystem-api
docker rm accountsystem-api
```

Si cambias `.env`, vuelve a ejecutar `docker run` después de retirar el contenedor. No necesitas reconstruir la imagen. Mantén `.env`, tokens y claves fuera de Git. Usa `TrustServerCertificate=True` solo para la demostración local.

## 4. Probar los endpoints

Los cuatro endpoints requieren Administrator u Operator. Los GET aceptan `pageNumber` (inicial 1) y `pageSize` (10 por defecto, máximo 100). Los filtros son opcionales. Omitir `isActive` incluye activos e inactivos.

| Endpoint | Uso y filtros |
|---|---|
| `GET /api/customers` | Clientes por `identification` exacta (máximo 20 caracteres) e `isActive`. |
| `GET /api/accounts` | Cuentas por `accountNumber` parcial, `customerIdentification` exacta (máximo 20 caracteres) e `isActive`. Se ignoran los espacios exteriores y las identificaciones vacías. |
| `GET /api/accounts/{accountId}/transactions` | Movimientos por GUID de cuenta. Admite `startDate` y `endDate` en ISO 8601 y `type` (1 débito, 2 crédito). |
| `POST /api/transfers` | Transfiere entre cuentas diferentes. Requiere el encabezado `Idempotency-Key`. |

### Ejemplo de transferencia

**La operación cambia los saldos de la base conectada.** Con los datos iniciales, busca `GET /api/customers?identification=CLI-000000000001` y consulta las dos cuentas de Ana con `GET /api/accounts?customerIdentification=CLI-000000000001`.

Genera una clave con `[guid]::NewGuid().ToString()` en PowerShell. Pégala en `Idempotency-Key` de `POST /api/transfers` y envía este JSON.

```json
{
  "sourceAccountId": "20000000-0000-4000-8000-000000000001",
  "destinationAccountId": "20000000-0000-4000-8000-000000000019",
  "amount": 25.00,
  "description": "Transferencia de prueba"
}
```

Una respuesta 200 incluye el Id y los saldos posteriores. Repetir el mismo cuerpo con la misma clave y usuario devuelve la transferencia original. Cambiar el monto con esa clave devuelve 409. Consulta los movimientos de ambas cuentas para comprobar el débito y el crédito.

## 5. Ejecutar las pruebas

```powershell
dotnet test AccountSystem.slnx -c Release
```

Las pruebas que requieren SQL Server se omiten por defecto. Para incluirlas necesitas Windows, autenticación integrada y `localhost\SQLEXPRESS`. Usa una base vacía exclusiva llamada `AccountSystemTestsDb`. La suite usa esa conexión fija, independiente de la API. Ejecuta solo el esquema 02, sin datos iniciales. Ejemplo con `sqlcmd` en una instancia donde esa base todavía no existe.

```powershell
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d master -Q "CREATE DATABASE AccountSystemTestsDb"
sqlcmd -S 'localhost\SQLEXPRESS' -E -C -b -d AccountSystemTestsDb -i Database/02_CreateSchema.sql
$env:ACCOUNT_SYSTEM_SQL_TESTS = '1'
dotnet test AccountSystem.slnx -c Release
```
