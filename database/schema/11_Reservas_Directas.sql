-- ============================================================
-- BLOQUE 11: RESERVAS DIRECTAS DE LA OPERADORA (WALK-INS)
-- Aprobado 2026-12-29. No cambia ni borra datos existentes.
-- Se puede ejecutar más de una vez.
-- ============================================================

-- 11.1 Reservation: la alianza pasa a ser opcional.
-- NULL = reserva directa de la operadora: no hay empresa reservante ni comisión, y BranchId es una sucursal de la operadora.
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Reservation') AND name = 'AllianceId' AND is_nullable = 0)
    ALTER TABLE dbo.Reservation ALTER COLUMN AllianceId UNIQUEIDENTIFIER NULL;
GO
