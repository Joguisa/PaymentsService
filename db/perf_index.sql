-- ====================================================================================
-- Bloque 2 - Optimización de consulta de historial de movimientos
-- Aplica un índice cobertor para resolver el Clustered Index Scan y Sort Operator.
-- ====================================================================================

DROP INDEX IF EXISTS IX_Movements_WalletId_CreatedAt ON dbo.Movements;

CREATE NONCLUSTERED INDEX IX_Movements_WalletId_CreatedAt
ON dbo.Movements (WalletId, CreatedAt DESC)
INCLUDE (Amount, Type);