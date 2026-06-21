# Incident Report — Duplicate Wallet Transfers

| | |
|---|---|
| **Incident ID** | INC-2026-0620-PAY |
| **Service** | PaymentsService (`POST /v1/transfers`) |
| **Severity** | P1 — incorrect customer balances |
| **Detected** | 2026-06-20, 09:15 UTC (customer reports) |
| **Status** | Resolved — fix deployed and verified |
| **Author** | Production Support |

## Summary

On 2026-06-20, a number of customers were charged twice for a single wallet-to-wallet
transfer. When the mobile app did not receive a response in time (a network timeout), it
automatically resent the same transfer request. The service did not recognise the second
request as a retry of the first, so it executed the transfer again. As a result, some senders
were debited twice and some recipients were credited twice for one intended payment. The
issue affected transfers made during an estimated window of **08:40–11:20 UTC** (about 2.5
hours), until the root cause was mitigated.

## Impact

The figures below are **preliminary estimates** based on retry patterns observed in the logs.
Exact numbers will be confirmed by the integrity-audit query (see Action item 3) before any
correction is applied:

- **Affected customers:** ~30–45 wallet holders (estimated).
- **Duplicated transactions:** ~50 transfers processed twice (estimated).
- **Value moved incorrectly:** on the order of **USD 3,000** in duplicate movements (estimated).
- **Business impact:** incorrect wallet balances, manual reconciliation effort, and a risk to
  customer trust. No money left the platform; all duplicated amounts remained inside customer
  wallets and are fully recoverable.

## Root cause

It is important to separate the trigger from the underlying cause:

- **Trigger:** a network timeout caused the mobile app to automatically resend the transfer
  request. The timeout itself was *not* the root cause — retries are normal and expected on
  mobile networks.
- **Root cause:** the transfer operation was **not idempotent**. The API had no way to
  distinguish a genuinely new transfer from a retry of a previous one, so every
  `POST /v1/transfers` was treated as a brand-new operation and the debit and credit were
  applied a second time.
- **Contributing factor:** at the time, the transfer was not processed as a single atomic
  unit. This did **not** cause the duplicate charges, but it was a separate weakness that could
  leave balances inconsistent if an operation failed midway. It was fixed alongside the main
  issue.

Causal chain: *network timeout → client retry → no idempotency control → duplicate transfer.*
The root cause is the third step, not the timeout.

## Resolution

We made the transfer operation idempotent:

- Clients now send a unique **`Idempotency-Key`** header with each transfer request (industry
  standard, used by Stripe and Adyen). The key is mandatory.
- Each transfer is recorded with its key under a **unique database index**. If a request arrives
  with a key that was already processed, the service returns the original result **without
  applying the transfer again**.
- The unique index also acts as a safety net under concurrency: if two identical requests race,
  only one can be stored, and the second receives the original outcome.
- The transfer is now committed **atomically** (all balance and movement changes succeed
  together or not at all), removing the partial-update risk.

The fix is deployed and covered by automated tests that reproduce the duplicate-retry scenario
and confirm the transfer is applied only once.

## Prevention / action items

| # | Action | Owner | Status |
|---|--------|-------|--------|
| 1 | Require an idempotency key on all state-changing payment endpoints | Backend | Done (transfers) |
| 2 | Update the mobile/client retry policy to **reuse the same key** on retries | Mobile | Pending |
| 3 | Run the integrity audit query to detect and refund affected balances | DBA / Support | Pending |
| 4 | Add alerting on duplicate-key collisions and on repeated transfers per wallet | Observability | Pending |
| 5 | Document idempotency as a required pattern in the API guidelines | Tech Lead | Pending |

**Known limitation / next step:** if the same idempotency key is reused with *different*
parameters (for example a different amount), the service currently treats it as the original
request. A future improvement is to detect this mismatch and reject it with a clear conflict
response.
