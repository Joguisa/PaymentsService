# Bloque 2 — Diagnóstico de base de datos (SQL Server)

Endpoint afectado: `GET /v1/wallets/{id}/movements`. Consulta que lo alimenta:

```sql
SELECT * FROM Movements WHERE WalletId = @walletId ORDER BY CreatedAt DESC;
```

## 1. Por qué se degrada bajo carga

La tabla `Movements` solo tiene el índice **clustered** del PK (`Id`). No hay índice sobre
`WalletId` ni sobre `CreatedAt`. Con ese estado, la consulta obliga a:

1. **Clustered Index Scan** — al no haber índice por `WalletId`, el motor recorre **todas** las
   filas de la tabla para quedarse con las de una billetera. El costo crece de forma lineal con el
   volumen total de movimientos (no con los de la billetera consultada).
2. **Sort** — como las filas no salen ordenadas por `CreatedAt`, se añade un operador `Sort` para
   el `ORDER BY ... DESC`. Es un operador **bloqueante** (debe materializar todo el conjunto antes
   de emitir) y, bajo presión de memoria, **derrama a tempdb**, agravando la latencia.

Bajo concurrencia el efecto se multiplica: cada petición escanea y ordena, lo que **retiene la
conexión más tiempo**. Conexiones lentas que no se liberan agotan el pool. Esto encaja con
`docs/incidents.log`:

- `WARN p95 latency on /wallets/{id}/movements = 4200ms (threshold 800ms)` → el scan + sort.
- `ERROR SqlException timeout expired (connection pool exhausted)` → conexiones retenidas por
  consultas lentas (se enlaza con el Bloque 3 de triaje).

## 2. Plan de ejecución: antes vs. después

| | Antes (sin índice) | Después (con el índice) |
|---|---|---|
| Acceso a datos | Clustered Index **Scan** (lee toda la tabla) | Index **Seek** (va directo a la billetera) |
| Orden | Operador **Sort** (bloqueante, posible spill a tempdb) | Sin Sort: las filas ya salen en orden |
| Columnas del `SELECT *` | Key Lookups al clustered por cada fila | Cubierto por `INCLUDE`: sin Key Lookups |
| Costo | Escala con el total de filas | Escala con las filas de la billetera |

## 3. Índice propuesto y justificación

```sql
CREATE NONCLUSTERED INDEX IX_Movements_WalletId_CreatedAt
ON dbo.Movements (WalletId, CreatedAt DESC)
INCLUDE (Amount, Type);
```

Justificación de columnas y orden:

- **`WalletId` primero** — es el predicado de **igualdad** (`WHERE WalletId = @id`). Como primera
  columna de la clave, habilita un **Index Seek** directo al rango de esa billetera. (Regla general:
  columnas de igualdad antes que las de rango/orden.)
- **`CreatedAt DESC` segundo** — coincide en columna **y dirección** con el `ORDER BY CreatedAt DESC`.
  Así las filas se leen ya ordenadas y se **elimina el operador Sort**. (SQL Server también puede
  recorrer un índice ASC hacia atrás, pero declararlo `DESC` deja la intención explícita y permite
  un scan hacia adelante, óptimo.)
- **`INCLUDE (Amount, Type)`** — la consulta es `SELECT *`, necesita todas las columnas. `Id` (clave
  clustered) y `WalletId`/`CreatedAt` (claves del índice) ya están presentes; añadir `Amount` y
  `Type` como columnas incluidas convierte el índice en **cobertor**, evitando los **Key Lookups**
  al clustered.

Trade-offs:

- `SELECT *` hace la cobertura **frágil**: si se agregan columnas a `Movements`, el índice deja de
  cubrir y reaparece el Key Lookup. Lo idiomático sería seleccionar columnas explícitas.
- **Costo de escritura**: el índice se mantiene en cada `INSERT`. Es aceptable porque el historial
  es de **lectura intensiva** y los movimientos son **append-only** (no hay updates que muevan filas).

## 4. Consulta de auditoría de integridad

Detecta billeteras cuyo `Balance` no coincide con la suma neta de movimientos (créditos − débitos).
Ver `db/integrity_audit.sql`. Puntos de diseño: `LEFT JOIN` (incluye billeteras sin movimientos),
`COALESCE` (suma nula → 0) y `HAVING` (deja solo las que no cuadran).

## 5. Verificación ejecutada

- **Índice creado** — `sys.indexes` confirma `IX_Movements_WalletId_CreatedAt` como `NONCLUSTERED`.
- **Auditoría** — sobre los datos semilla devuelve **solo la billetera 3** (Marta Ruiz):
  `Balance 250.0000`, `NetMovements 200.0000`, `Difference 50.0000`; las billeteras 1 y 2 cuadran y
  se excluyen. Coincide con la inconsistencia sembrada en `schema.sql`.
