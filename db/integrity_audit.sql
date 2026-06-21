-- ====================================================================================
-- Bloque 2 - Auditoría de integridad de billeteras
-- Detecta billeteras cuyo Balance no coincide con la suma neta de sus movimientos.
-- ====================================================================================

SELECT 
    w.Id,
    w.Name,
    w.Balance,
    COALESCE(SUM(CASE m.Type WHEN 'Credit' THEN m.Amount
                             WHEN 'Debit'  THEN -m.Amount
                             ELSE 0 END), 0) AS NetMovements,
    w.Balance - COALESCE(SUM(CASE m.Type WHEN 'Credit' THEN m.Amount
                                         WHEN 'Debit'  THEN -m.Amount
                                         ELSE 0 END), 0) AS Difference
FROM dbo.Wallets w
LEFT JOIN dbo.Movements m ON m.WalletId = w.Id
GROUP BY w.Id, w.Name, w.Balance
HAVING w.Balance <> COALESCE(SUM(CASE m.Type WHEN 'Credit' THEN m.Amount
                                             WHEN 'Debit'  THEN -m.Amount
                                             ELSE 0 END), 0)
ORDER BY ABS(w.Balance - COALESCE(SUM(CASE m.Type WHEN 'Credit' THEN m.Amount
                                                  WHEN 'Debit'  THEN -m.Amount
                                                  ELSE 0 END), 0)) DESC;