# PaymentsService

API REST (.NET 10) para gestionar **billeteras** y **transferencias de saldo** entre ellas. Este es el servicio que opera actualmente en producción y sobre el que trabajarás durante la prueba práctica.

## Arquitectura

Clean Architecture con cuatro proyectos:

```
src/
  PaymentsService.Domain/         Entidades del dominio
  PaymentsService.Application/    Casos de uso, servicios y puertos (interfaces)
  PaymentsService.Infrastructure/ EF Core, repositorios, DbContext (SQL Server)
  PaymentsService.Api/            Minimal API, autenticacion JWT, endpoints
tests/
  PaymentsService.Tests/          xUnit + NSubstitute
db/
  schema.sql                      Esquema y datos de ejemplo
  perf_index.sql                  Índice de performance para /movements (Bloque 2)
  integrity_audit.sql             Auditoría de saldo vs. movimientos (Bloque 2)
```

## Requisitos

- .NET 10 SDK
- SQL Server (local o vía Docker)

## Puesta en marcha

1. Levantar SQL Server y esperar a que esté `healthy`:

   ```powershell
   docker compose up -d db
   docker compose ps          # aguarda hasta ver el contenedor 'db' como healthy (~30-60s)
   ```

2. Crear la base y cargar el esquema + datos de ejemplo. Estos comandos usan el `sqlcmd` **dentro
   del contenedor** (no necesitas instalar nada en el host) y se ejecutan en **PowerShell**:

   ```powershell
   # Crear la base Payments si no existe (idempotente)
   docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Your_strong_password123" -C -Q "IF DB_ID('Payments') IS NULL CREATE DATABASE Payments;"

   # Cargar el esquema y los datos semilla
   Get-Content db/schema.sql | docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Your_strong_password123" -C -d Payments
   ```

   > En bash, usa redirección en vez de `Get-Content`:
   > `docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd ... -d Payments < db/schema.sql`

3. Ejecutar la API:

   ```bash
   dotnet run --project src/PaymentsService.Api
   ```

4. Ejecutar las pruebas:

   ```bash
   dotnet test
   ```

## Autenticación

Los endpoints de creación y transferencia requieren un bearer token. Para obtener uno en desarrollo:

```bash
curl -X POST http://localhost:5080/v1/auth/token \
  -H "Content-Type: application/json" \
  -d '{"username":"support"}'
```

Usa el `access_token` devuelto en el header `Authorization: Bearer <token>`.

## Endpoints

| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| POST | `/v1/auth/token` | No | Emite un token de desarrollo |
| POST | `/v1/wallets` | Sí | Crea una billetera |
| GET | `/v1/wallets/{id}` | Sí | Consulta una billetera |
| POST | `/v1/transfers` | Sí | Transfiere saldo entre billeteras (requiere header `Idempotency-Key`) |
| POST | `/v1/transfers/{id}/reversal` | Sí | Revierte una transferencia (Bloque 5) |
| GET | `/v1/wallets/{id}/movements` | No | Historial de movimientos |

> **`POST /v1/transfers` requiere el header `Idempotency-Key`** (obligatorio). Si falta, la API
> responde `400`. Reintentos con la misma clave no re-aplican la transferencia; ver Bloque 1.2.

### Ejemplos

Crear billetera:

```json
POST /v1/wallets
{ "documentId": "0102030405", "name": "Ana Torres", "initialBalance": 100 }
```

Transferir (con header de idempotencia):

```http
POST /v1/transfers
Idempotency-Key: 11111111-1111-1111-1111-111111111111

{ "fromWalletId": 1, "toWalletId": 2, "amount": 25.5 }
```

Ver `requests.http` para el flujo completo (transferencia, replay idempotente, reversa, errores).

---

## Solución de la prueba práctica

Trabajo realizado sobre el servicio provisto. Cada bloque tiene su documento de análisis en `docs/`.

### Qué se resolvió

| Bloque | Tema | Entregables |
|--------|------|-------------|
| **1 — RCA (30%)** | Tipo monetario `double→decimal`, atomicidad (Unit of Work + un solo `SaveChanges`) con validaciones (monto > 0, fondos), e idempotencia con header `Idempotency-Key` + índice único. | Código + tests · [`docs/RCA-block1.md`](docs/RCA-block1.md) |
| **2 — SQL (20%)** | Diagnóstico de la lentitud de `/movements`, índice cobertor y query de auditoría de integridad. | [`db/perf_index.sql`](db/perf_index.sql) · [`db/integrity_audit.sql`](db/integrity_audit.sql) · [`docs/RCA-block2-sql.md`](docs/RCA-block2-sql.md) |
| **3 — Triaje (10%)** | Clasificación P1–P4 de los 6 eventos + orden de atención justificado. | [`docs/RCA-block3-triage.md`](docs/RCA-block3-triage.md) |
| **4 — Incident report (10%)** | RCA en inglés del incidente de transferencia duplicada. | [`docs/RCA-block4-incident-report.md`](docs/RCA-block4-incident-report.md) |
| **5 — Reversa (20%)** | Endpoint `POST /v1/transfers/{id}/reversal` atómico, sin doble reversa ni saldo negativo en destino, con códigos HTTP coherentes (200/400/404/409). | Código + tests |
| **6 — Observabilidad (10%)** | Métricas/logs/alertas para detección temprana y mejoras de MTTD/MTTR. | [`IMPROVEMENTS.md`](IMPROVEMENTS.md) |

### Cómo correr la solución

Igual que la *Puesta en marcha* de arriba. Pasos adicionales de esta solución (PowerShell, vía el
contenedor):

```powershell
# (Bloque 2) Aplicar el índice de performance sobre Movements
Get-Content db/perf_index.sql | docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Your_strong_password123" -C -d Payments

# (Bloque 2) Ejecutar la auditoría de integridad (detecta la billetera 3 sembrada inconsistente)
Get-Content db/integrity_audit.sql | docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Your_strong_password123" -C -d Payments

# (Opcional) Verificar que el esquema quedó sincronizado: deben listarse Movements, Transfers, Wallets
docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Your_strong_password123" -C -d Payments -Q "SELECT name FROM sys.tables ORDER BY name;"

# Pruebas (15 tests: precisión decimal, atomicidad, idempotencia, reversa)
dotnet test
```

### Limitaciones conocidas y priorización

Bajo la restricción de 24h se priorizó el comportamiento correcto de los tres conceptos centrales
(atomicidad, tipo monetario, idempotencia) y la extensión del Bloque 5. Se documentaron, en vez de
implementar, las siguientes mejoras:

- **Concurrencia optimista:** transferencias simultáneas sobre la misma billetera podrían pisarse
  (no hay `rowversion`). El índice único cubre el duplicado por idempotencia; el *lost update*
  general queda como siguiente paso.
- **Paridad de idempotencia:** reusar una `Idempotency-Key` con parámetros distintos devuelve el
  resultado original; lo ideal sería rechazarlo con `409`.
- **Manejo de errores en producción:** el `400` actual expone la *Developer Exception Page* (corre
  en `Development`); en producción debería responder `ProblemDetails`. Detallado en `IMPROVEMENTS.md`.
