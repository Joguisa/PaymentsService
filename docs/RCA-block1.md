# Bloque 1 — Análisis de causa raíz (RCA) y resolución

Servicio: **PaymentsService** · Método afectado: `Application/Transfers/TransferService.cs`

Se reportaron tres incidentes sobre el flujo de transferencias. Para cada uno se documenta
**síntoma → causa raíz → corrección → verificación**, con el test y el commit asociados.

---

## Incidente 1 — Diferencias de centavos en montos con decimales

- **Síntoma:** clientes con saldo incorrecto (diferencias de centavos) tras transferir montos
  fraccionarios.
- **Causa raíz:** los montos se manejaban como `double` en C# (`Wallet.Balance`, `Movement.Amount`
  y los parámetros de transferencia/creación). `double` es punto flotante binario (IEEE-754) y no
  representa exactamente fracciones decimales: acumular operaciones deriva el valor
  (`0.1` sumado 10 veces = `0.999...`). Las columnas de BD ya eran `decimal(19,4)`, de modo que el
  defecto vivía únicamente en la capa C#.
- **Corrección:** migrar todos los tipos monetarios a `decimal` (entidades, servicios y DTOs). La
  configuración EF y las columnas ya estaban en `decimal(19,4)`, así que no requirió cambios de BD.
  - Commit: `fix: use decimal for monetary values to avoid floating-point drift`
- **Verificación:** `TransferServiceTests.TransferAsync_ShouldPreserveExactBalance_WhenAccumulatingFractionalAmounts`
  — 10 transferencias de `0.1` deben sumar exactamente `1.0`. Falla con `double` (`0.999...`), pasa
  con `decimal`. Validado además de punta a punta: el saldo persiste como `100.0000`.

---

## Incidente 2 — Transferencia duplicada al reintentar

- **Síntoma:** un cliente reportó que una transferencia se ejecutó dos veces tras reintentar desde
  la app (la app reenvía la petición tras un timeout de red).
- **Causa raíz:** la operación no era idempotente. No existía forma de reconocer que una segunda
  petición era el **reintento** de la misma intención: no había clave de idempotencia ni registro
  de la transferencia, así que cada petición se aplicaba como una transferencia nueva.
- **Corrección:** idempotencia con **clave provista por el cliente** (header `Idempotency-Key`,
  obligatoria; estándar Stripe/Adyen).
  - Nueva entidad/tabla `Transfer` (`Id`, `From`, `To`, `Amount`, `IdempotencyKey`, `Status`,
    `CreatedAt`) con **índice único** sobre `IdempotencyKey`.
  - `TransferService` consulta la clave antes de aplicar; si ya existe, devuelve el resultado
    original sin re-aplicar (replay).
  - Bajo concurrencia el pre-check no basta: el **índice único** es el árbitro. Si una petición
    paralela con la misma clave ganó la carrera, el commit falla; ese fallo se traduce a
    `UniqueConstraintViolationException` (en el `UnitOfWork`, sin filtrar tipos EF a Application) y
    el servicio re-consulta la transferencia original y devuelve su resultado.
  - La clave obligatoria evita además el caso de índice único con múltiples `NULL` en SQL Server.
  - Commit: `feat: add idempotent transfers keyed by client Idempotency-Key header`
- **Verificación:**
  - `TransferAsync_ShouldNotReapply_WhenKeyAlreadyProcessed` — misma clave ya procesada → no se
    re-aplica (saldo intacto, sin commit).
  - `TransferAsync_ShouldReturnOriginal_WhenConcurrentDuplicateHitsUniqueIndex` — el árbitro de
    unicidad bajo concurrencia devuelve el resultado original.
  - `TransferAsync_ShouldFail_WhenIdempotencyKeyIsMissing` — clave obligatoria.
  - Validado de punta a punta: 1.ª transferencia `100 → 74.5`; replay con la misma clave → sigue en
    `74.5` (HTTP 200, sin segundo débito); sin header → `400 Bad Request`.

---

## Incidente 3 — Inconsistencia parcial ante fallo a media operación

- **Síntoma:** estados inconsistentes (un débito sin su crédito, o movimientos sin actualización de
  saldo) cuando una operación fallaba a mitad del proceso.
- **Causa raíz:** **falta de atomicidad**. Cada método de repositorio
  (`WalletRepository.AddAsync/UpdateAsync`, `MovementRepository.AddAsync`) ejecutaba su propio
  `SaveChangesAsync()`. Una transferencia disparaba así **cuatro transacciones independientes**
  (2 updates + 2 inserts); un fallo entre ellas dejaba parte de los cambios persistidos.
  Adicionalmente, no había validaciones de negocio (monto y fondos).
- **Corrección (Opción B — Unit of Work):** se retiró el `SaveChanges` de los repositorios (solo
  apilan cambios en el ChangeTracker) y se centralizó **un único `SaveChangesAsync`** en el
  servicio, vía el puerto `IUnitOfWork`. EF Core envuelve ese único save en una transacción
  implícita: todos los cambios persisten o ninguno. Se añadieron las validaciones faltantes:
  **monto > 0** y **fondos suficientes** (el guard de billetera inexistente ya existía).
  - Commit: `fix: make transfers atomic via unit of work and validate amount and funds`
- **Verificación:**
  - `TransferAsync_ShouldCommitOnce_WhenTransferSucceeds` — un solo commit, no cuatro.
  - `TransferAsync_ShouldNotCommit_WhenAMovementFails` — si un paso falla antes del save, no se
    persiste nada parcial.
  - `TransferAsync_ShouldFail_WhenAmountIsNotPositive` y `..._WhenFundsAreInsufficient`.

---

## Limitaciones conocidas y mejoras futuras

- **Concurrencia optimista (lost update):** dos transferencias simultáneas sobre la misma billetera
  pueden pisarse (patrón read-modify-write sin token de concurrencia; `Wallet` tiene `UpdatedAt`
  pero no `rowversion`). La protección sería concurrencia optimista con `rowversion`. Queda fuera de
  los tres conceptos evaluados (atomicidad, tipo monetario, idempotencia) y se documenta como
  siguiente paso, no se implementó.
- **Respuestas de error en producción:** el `400` actual expone la *Developer Exception Page*
  (stack trace) porque el servicio corre en `Development`. En producción debería devolver un cuerpo
  limpio tipo **ProblemDetails**, sin stack. Se retoma en el Bloque 6 (observabilidad) / README.
