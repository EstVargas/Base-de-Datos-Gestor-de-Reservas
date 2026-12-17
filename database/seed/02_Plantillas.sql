-- ============================================================
-- SEED 02: Plantillas de notificación por correo (spec 2.11), español e inglés.
-- Idempotente. Las variables {{...}} las reemplaza el envío (paso 4 del plan).
-- ============================================================
SET NOCOUNT ON;
DECLARE @System UNIQUEIDENTIFIER = '00000000-0000-0000-0000-000000000001';

IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CREATED_EMAIL_ES')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000001', N'RESERVATION_CREATED_EMAIL_ES', N'Nueva reserva', N'RESERVATION_CREATED', N'EMAIL', N'Nueva reserva: {{TourName}}', N'Se recibió la reserva {{ReservationCode}} para {{TourName}} el {{TourDate}} a las {{StartTime}} ({{Participants}} personas). {{PickupInfo}} Ingrese al sistema para confirmarla o rechazarla.', N'es', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CREATED_EMAIL_EN')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000002', N'RESERVATION_CREATED_EMAIL_EN', N'New reservation', N'RESERVATION_CREATED', N'EMAIL', N'New reservation: {{TourName}}', N'Reservation {{ReservationCode}} for {{TourName}} on {{TourDate}} at {{StartTime}} ({{Participants}} people) was received. {{PickupInfo}} Sign in to confirm or reject it.', N'en', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_MODIFIED_EMAIL_ES')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000003', N'RESERVATION_MODIFIED_EMAIL_ES', N'Reserva modificada', N'RESERVATION_MODIFIED', N'EMAIL', N'Reserva modificada: {{TourName}}', N'La reserva {{ReservationCode}} de {{TourName}} cambió: ahora es el {{TourDate}} a las {{StartTime}} con {{Participants}} personas. {{PickupInfo}}', N'es', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_MODIFIED_EMAIL_EN')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000004', N'RESERVATION_MODIFIED_EMAIL_EN', N'Reservation changed', N'RESERVATION_MODIFIED', N'EMAIL', N'Reservation changed: {{TourName}}', N'Reservation {{ReservationCode}} for {{TourName}} changed: it is now on {{TourDate}} at {{StartTime}} with {{Participants}} people. {{PickupInfo}}', N'en', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CONFIRMED_EMAIL_ES')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000005', N'RESERVATION_CONFIRMED_EMAIL_ES', N'Reserva confirmada', N'RESERVATION_CONFIRMED', N'EMAIL', N'Reserva confirmada: {{TourName}}', N'La reserva {{ReservationCode}} de {{TourName}} para el {{TourDate}} a las {{StartTime}} está confirmada. {{PickupInfo}}', N'es', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CONFIRMED_EMAIL_EN')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000006', N'RESERVATION_CONFIRMED_EMAIL_EN', N'Reservation confirmed', N'RESERVATION_CONFIRMED', N'EMAIL', N'Reservation confirmed: {{TourName}}', N'Reservation {{ReservationCode}} for {{TourName}} on {{TourDate}} at {{StartTime}} is confirmed. {{PickupInfo}}', N'en', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_REJECTED_EMAIL_ES')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000007', N'RESERVATION_REJECTED_EMAIL_ES', N'Reserva rechazada', N'RESERVATION_REJECTED', N'EMAIL', N'Reserva rechazada: {{TourName}}', N'La reserva {{ReservationCode}} de {{TourName}} para el {{TourDate}} fue rechazada. Motivo: {{Reason}}', N'es', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_REJECTED_EMAIL_EN')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000008', N'RESERVATION_REJECTED_EMAIL_EN', N'Reservation rejected', N'RESERVATION_REJECTED', N'EMAIL', N'Reservation rejected: {{TourName}}', N'Reservation {{ReservationCode}} for {{TourName}} on {{TourDate}} was rejected. Reason: {{Reason}}', N'en', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CANCELLED_EMAIL_ES')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000009', N'RESERVATION_CANCELLED_EMAIL_ES', N'Reserva cancelada', N'RESERVATION_CANCELLED', N'EMAIL', N'Reserva cancelada: {{TourName}}', N'La reserva {{ReservationCode}} de {{TourName}} para el {{TourDate}} fue cancelada. Motivo: {{Reason}}', N'es', 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplate WHERE Code = N'RESERVATION_CANCELLED_EMAIL_EN')
    INSERT INTO dbo.NotificationTemplate (NotificationTemplateId, Code, Name, EventType, Channel, Subject, Body, LanguageCode, IsActive, CreatedBy)
    VALUES ('50000000-0000-0000-0000-000000000010', N'RESERVATION_CANCELLED_EMAIL_EN', N'Reservation cancelled', N'RESERVATION_CANCELLED', N'EMAIL', N'Reservation cancelled: {{TourName}}', N'Reservation {{ReservationCode}} for {{TourName}} on {{TourDate}} was cancelled. Reason: {{Reason}}', N'en', 1, @System);
GO

-- Bloque 9 (2026-12-17): las plantillas de reserva nueva, modificada y confirmada incluyen el pick up.
-- {{PickupInfo}} es una frase con la hora y el lugar del pick up, o el punto de encuentro si el cliente llega por su cuenta.
-- Actualiza bases que ya tenían las plantillas; no toca plantillas que alguien ya cambió para usar {{PickupInfo}}.
UPDATE dbo.NotificationTemplate SET Body = REPLACE(Body, N'Ingrese al sistema', N'{{PickupInfo}} Ingrese al sistema')
WHERE Code = N'RESERVATION_CREATED_EMAIL_ES' AND Body NOT LIKE N'%{{PickupInfo}}%';
UPDATE dbo.NotificationTemplate SET Body = REPLACE(Body, N'Sign in to', N'{{PickupInfo}} Sign in to')
WHERE Code = N'RESERVATION_CREATED_EMAIL_EN' AND Body NOT LIKE N'%{{PickupInfo}}%';
UPDATE dbo.NotificationTemplate SET Body = Body + N' {{PickupInfo}}'
WHERE Code IN (N'RESERVATION_MODIFIED_EMAIL_ES', N'RESERVATION_MODIFIED_EMAIL_EN', N'RESERVATION_CONFIRMED_EMAIL_ES', N'RESERVATION_CONFIRMED_EMAIL_EN')
  AND Body NOT LIKE N'%{{PickupInfo}}%';
GO
