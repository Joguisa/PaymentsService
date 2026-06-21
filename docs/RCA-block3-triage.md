# Bloque 3 — Triaje y clasificación de incidentes

Extracto del canal de monitoreo (`docs/incidents.log`) clasificado como primer punto de contacto.

## Criterio de severidad (P1–P4)

| Nivel | Significado | Tiempo de respuesta |
|-------|-------------|---------------------|
| **P1 — Crítico** | Función core caída o datos en riesgo (pagos/transferencias/escrituras fallan). Sin workaround. Impacto amplio. | Inmediato, all-hands |
| **P2 — Alto** | Degradación seria de un flujo clave o muchos usuarios; parcial pero con riesgo de escalar a P1. | Minutos, urgente |
| **P3 — Medio** | Problema localizado o parcial; experiencia degradada con workaround o radio de impacto limitado. | Horario laboral |
| **P4 — Bajo** | Menor, informativo o auto-recuperable; sin impacto inmediato al usuario. | Backlog / monitorear |

## Tabla de triaje

| Evento | Severidad | Causa probable | Acción inmediata | Delegar / Escalar |
|--------|:---------:|----------------|------------------|-------------------|
| `10:09:18 CRIT payments-db` — Transaction log lleno; escrituras fallando | **P1** | Log de transacciones sin truncar (modelo FULL sin backups de log, o una transacción/carga grande lo llenó). | Liberar el log ya: backup del log o añadir archivo; revisar recovery model y los jobs de backup. | **DBA** (urgente) |
| `10:03:40 ERROR payments-api` — SqlException timeout (connection pool exhausted) | **P1** | Conexiones retenidas por consultas lentas (ver evento de p95) y/o transacciones que no liberan por el log lleno. API fallando de forma generalizada. | Reciclar/ampliar el pool; mitigar la consulta lenta; verificar el estado de la BD. | **Backend on-call + DBA** |
| `10:02:11 WARN payments-api` — p95 en `/wallets/{id}/movements` = 4200ms (umbral 800ms) | **P2** | Falta de índice en `Movements`: Clustered Index Scan + Sort (ver **Bloque 2**). Es el disparador crónico del agotamiento del pool. | Desplegar el índice cobertor (`db/perf_index.sql`); a corto plazo, timeouts/paginación. | **Backend / DBA** |
| `10:05:55 ERROR auth-service` — JWT signature validation failed (312 req/60s) | **P2** | Desajuste de clave de firma / rotación, clock skew, o tráfico malicioso. Bloquea acceso a endpoints protegidos. | Revisar rotación/clave de firma y correlacionar con el deploy v2.14.0; si se sospecha ataque, escalar. | **Equipo Auth/Identity (+ Security si es ataque)** |
| `10:07:02 INFO payments-api` — Deploy v2.14.0 completado | **P4** (info) | No es un incidente: es el pivote de correlación. **Sucede DESPUÉS** de la latencia (10:02) y del pool exhausted (10:03), así que no es el disparador de esos dos. | Evaluar si introdujo escrituras pesadas (posible relación con el log lleno a las 10:09); rollback solo si se correlaciona. | **Release / DevOps** |
| `10:11:44 WARN notifications` — Email provider 429 (rate limited), retrying with backoff | **P4** | Pico de volumen o cuota del proveedor. Feature periférico (notificaciones), **auto-recuperable** por el backoff. | Monitorear; si persiste, pedir aumento de cuota o throttling. | **Equipo Notifications** |

## Orden de atención y justificación

Se atiende por **impacto al negocio y apalancamiento causal**, no por orden cronológico:

1. **`payments-db` log lleno (P1)** — primero. Las escrituras fallando = core de pagos caído y **datos en riesgo**; además, las transacciones que no cierran por el log lleno **alimentan** el agotamiento del pool. Liberar el log es la mayor palanca.
2. **`connection pool exhausted` (P1)** — segundo. Restaurar disponibilidad de la API (reciclar el pool) en cuanto la BD empiece a recuperarse; está acoplado a (1) y (3).
3. **p95 en `/movements` (P2)** — el origen crónico de la presión sobre el pool. Desplegar el índice del **Bloque 2** elimina la causa raíz de lectura y previene la recurrencia del evento anterior.
4. **Fallos de JWT (P2)** — pista **paralela e independiente**: distinto servicio y radio de impacto. Lo trabaja el equipo de Auth en simultáneo sin bloquear lo anterior.
5. **Deploy v2.14.0 (P4/info)** — no es una acción correctiva sino el ancla de correlación: la línea de tiempo descarta que haya causado la degradación inicial (la precede), pero conviene revisarlo frente al log lleno (10:09, posterior al deploy).
6. **Email 429 (P4)** — último: periférico y auto-recuperable por backoff.

### Narrativa de correlación

Dos hilos de causa raíz, posiblemente independientes, estresando el sistema en paralelo:
- **Lectura:** índice ausente → `/movements` lento (10:02) → conexiones retenidas → pool agotado (10:03).
- **Escritura:** log de transacciones lleno (10:09) → escrituras fallando, que compounden el problema de conexiones.

El deploy (10:07) queda en medio pero **postdata** los primeros fallos, así que no es el disparador del incidente principal. Los fallos de JWT (10:05) son una preocupación aparte.
