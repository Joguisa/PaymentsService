# IMPROVEMENTS — Propuesta de observabilidad

Propuesta (no implementada) para detectar antes los incidentes de los Bloques 1 y 3, y reducir
MTTD (tiempo de detección) y MTTR (tiempo de resolución).

## 1. Métricas, logs y alertas que habrían detectado los incidentes

**Invariantes de negocio (Bloque 1 — saldos incorrectos, duplicados, inconsistencia parcial)**
- **Job de auditoría de integridad** programado (reusa `db/integrity_audit.sql`): alerta si alguna
  billetera tiene `Balance ≠ suma neta de movimientos`. Habría detectado la pérdida de centavos
  (1.1), la inconsistencia parcial (1.3) y el daño de los duplicados (1.2) **sin esperar al cliente**.
- **Contador de reintentos / colisiones de `Idempotency-Key`** y de transferencias repetidas por
  billetera en una ventana corta → detecta el patrón de duplicado (1.2) en tiempo real.

**Salud de infraestructura (Bloque 3)**
- **Latencia por endpoint** (histograma p50/p95/p99) con alerta basada en SLO. El p95 de
  `/movements` ya superaba el umbral (4200ms vs 800ms) pero solo quedó como `WARN`: faltó
  convertirlo en alerta accionable.
- **Pool de conexiones**: utilización, conexiones en espera y duración de queries. Alerta
  **proactiva** (p. ej. >80% de uso) antes del `connection pool exhausted`.
- **Espacio del transaction log de SQL Server** (% usado) con alerta al 80%. Es el incidente más
  prevenible: habría avisado **antes** de que las escrituras fallaran (CRIT a las 10:09).
- **Tasa de fallos de autenticación** (JWT) con alerta por anomalía (los 312 fallos/60s).

**Trazabilidad**
- **Logs estructurados con correlation-id** por request (idempotency key, wallets, monto,
  resultado) para rastrear un duplicado o un fallo parcial en segundos.
- **Anotaciones de deploy** en los dashboards para correlacionar picos con releases (el caso
  v2.14.0): permite confirmar o **descartar** el deploy como causa, como se hizo en el triaje.

## 2. Cambios de proceso y monitoreo (MTTD / MTTR)

**Reducir MTTD**
- Pasar de `WARN` pasivos a **alertas accionables enrutadas** con paging on-call según el criterio
  de severidad P1–P4 (Bloque 3): un P1 debe paginar de inmediato, no esperar al reporte del cliente.
- **Checks sintéticos / canary** sobre los flujos críticos (transferencia e historial) cada minuto.

**Reducir MTTR**
- **Runbooks por alerta** (ej.: "transaction log lleno → backup del log / añadir archivo").
- **Dashboards** que agrupen las señales correlacionadas (latencia + pool + log + deploys) en una
  sola vista para diagnosticar la cadena causal rápido.
- **Marcadores de deploy + rollback fácil** y la query de auditoría lista para acotar y reparar el
  daño (refund dirigido).

## 3. Hallazgo de manejo de errores (a corregir en producción)

El `400` actual expone la **Developer Exception Page** (stack trace) por correr en `Development`.
En producción debería responder **ProblemDetails** (cuerpo limpio, sin stack): mejora la telemetría
de errores del cliente y evita **filtrar internals** del servicio.
