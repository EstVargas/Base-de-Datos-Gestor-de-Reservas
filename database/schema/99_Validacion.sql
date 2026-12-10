-- Verificar que existen las 31 tablas (28 originales + 3 del bloque 8)
SELECT COUNT(*) AS TotalTablas
FROM sys.tables
WHERE schema_id = SCHEMA_ID('dbo')
  AND name IN (
    'Company','CompanyType','Branch','Alliance',
    'User','Role','Permission','RolePermission','UserPermission',
    'Tour','TourSchedule','OperationCalendar','OperationCalendarException',
    'Reservation','Participant',
    'Notification','NotificationTemplate','AuditLog','FileAttachment',
    'ReservationStatusHistory','PriceHistory',
    'CompanyStatus','BranchStatus','UserStatus','TourStatus',
    'ScheduleStatus','ReservationStatus','AllianceStatus',
    'AllianceTourCommission','TourCancellationRule','Settlement'
  );
-- Debe retornar 31

-- Verificar todas las FK
SELECT
    fk.name AS FK_Name,
    OBJECT_NAME(fk.parent_object_id) AS Tabla,
    OBJECT_NAME(fk.referenced_object_id) AS Referencia
FROM sys.foreign_keys fk
WHERE SCHEMA_NAME(fk.schema_id) = 'dbo'
ORDER BY Tabla;

-- Verificar todos los CHECK
SELECT
    name AS ConstraintName,
    OBJECT_NAME(parent_object_id) AS Tabla,
    definition
FROM sys.check_constraints
WHERE SCHEMA_NAME(schema_id) = 'dbo'
ORDER BY Tabla;