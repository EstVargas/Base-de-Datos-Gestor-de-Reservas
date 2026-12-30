-- ============================================================
-- SEED 01: Catálogos base (estados, tipos de empresa, roles, permisos)
-- Idempotente: se puede ejecutar varias veces. Inserta por Code si no existe.
-- No modifica el esquema. CreatedBy = usuario de sistema (no existe como fila en dbo.[User]).
-- ============================================================
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
DECLARE @System UNIQUEIDENTIFIER = '00000000-0000-0000-0000-000000000001';

-- CompanyStatus
IF NOT EXISTS (SELECT 1 FROM dbo.CompanyStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.CompanyStatus (CompanyStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('11000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activa', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.CompanyStatus WHERE Code = N'SUSPENDED')
    INSERT INTO dbo.CompanyStatus (CompanyStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('11000000-0000-0000-0000-000000000002', N'SUSPENDED', N'Suspendida', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.CompanyStatus WHERE Code = N'INACTIVE')
    INSERT INTO dbo.CompanyStatus (CompanyStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('11000000-0000-0000-0000-000000000003', N'INACTIVE', N'Inactiva', 3, 1, @System);

-- BranchStatus
IF NOT EXISTS (SELECT 1 FROM dbo.BranchStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.BranchStatus (BranchStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('12000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activa', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.BranchStatus WHERE Code = N'INACTIVE')
    INSERT INTO dbo.BranchStatus (BranchStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('12000000-0000-0000-0000-000000000002', N'INACTIVE', N'Inactiva', 2, 1, @System);

-- UserStatus
IF NOT EXISTS (SELECT 1 FROM dbo.UserStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.UserStatus (UserStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('13000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activo', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.UserStatus WHERE Code = N'INACTIVE')
    INSERT INTO dbo.UserStatus (UserStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('13000000-0000-0000-0000-000000000002', N'INACTIVE', N'Inactivo', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.UserStatus WHERE Code = N'SUSPENDED')
    INSERT INTO dbo.UserStatus (UserStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('13000000-0000-0000-0000-000000000003', N'SUSPENDED', N'Suspendido', 3, 1, @System);

-- TourStatus
IF NOT EXISTS (SELECT 1 FROM dbo.TourStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.TourStatus (TourStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('14000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activo', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.TourStatus WHERE Code = N'INACTIVE')
    INSERT INTO dbo.TourStatus (TourStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('14000000-0000-0000-0000-000000000002', N'INACTIVE', N'Inactivo', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.TourStatus WHERE Code = N'BLOCKED')
    INSERT INTO dbo.TourStatus (TourStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('14000000-0000-0000-0000-000000000003', N'BLOCKED', N'Bloqueado', 3, 1, @System);

-- ScheduleStatus
IF NOT EXISTS (SELECT 1 FROM dbo.ScheduleStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.ScheduleStatus (ScheduleStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('15000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activo', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ScheduleStatus WHERE Code = N'BLOCKED')
    INSERT INTO dbo.ScheduleStatus (ScheduleStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('15000000-0000-0000-0000-000000000002', N'BLOCKED', N'Bloqueado', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ScheduleStatus WHERE Code = N'INACTIVE')
    INSERT INTO dbo.ScheduleStatus (ScheduleStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('15000000-0000-0000-0000-000000000003', N'INACTIVE', N'Inactivo', 3, 1, @System);

-- ReservationStatus
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'REQUESTED')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000001', N'REQUESTED', N'Solicitada', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'CONFIRMED')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000002', N'CONFIRMED', N'Confirmada', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'REJECTED')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000003', N'REJECTED', N'Rechazada', 3, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'CANCELLED')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000004', N'CANCELLED', N'Cancelada', 4, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'COMPLETED')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000005', N'COMPLETED', N'Completada', 5, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.ReservationStatus WHERE Code = N'NO_SHOW')
    INSERT INTO dbo.ReservationStatus (ReservationStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('16000000-0000-0000-0000-000000000006', N'NO_SHOW', N'No Show', 6, 1, @System);

-- AllianceStatus
IF NOT EXISTS (SELECT 1 FROM dbo.AllianceStatus WHERE Code = N'ACTIVE')
    INSERT INTO dbo.AllianceStatus (AllianceStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('17000000-0000-0000-0000-000000000001', N'ACTIVE', N'Activa', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.AllianceStatus WHERE Code = N'SUSPENDED')
    INSERT INTO dbo.AllianceStatus (AllianceStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('17000000-0000-0000-0000-000000000002', N'SUSPENDED', N'Suspendida', 2, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.AllianceStatus WHERE Code = N'FINISHED')
    INSERT INTO dbo.AllianceStatus (AllianceStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('17000000-0000-0000-0000-000000000003', N'FINISHED', N'Finalizada', 3, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.AllianceStatus WHERE Code = N'PENDING')
    INSERT INTO dbo.AllianceStatus (AllianceStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('17000000-0000-0000-0000-000000000004', N'PENDING', N'Pendiente de aceptación', 4, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.AllianceStatus WHERE Code = N'REJECTED')
    INSERT INTO dbo.AllianceStatus (AllianceStatusId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('17000000-0000-0000-0000-000000000005', N'REJECTED', N'Rechazada', 5, 1, @System);

-- CompanyType
IF NOT EXISTS (SELECT 1 FROM dbo.CompanyType WHERE Code = N'OPERATOR')
    INSERT INTO dbo.CompanyType (CompanyTypeId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('20000000-0000-0000-0000-000000000001', N'OPERATOR', N'Operadora de Tours', 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.CompanyType WHERE Code = N'RESERVANT')
    INSERT INTO dbo.CompanyType (CompanyTypeId, Code, Name, DisplayOrder, IsActive, CreatedBy) VALUES ('20000000-0000-0000-0000-000000000002', N'RESERVANT', N'Empresa Reservante', 2, 1, @System);

-- Role (fijos, IsSystem = 1)
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Code = N'SUPER_ADMIN')
    INSERT INTO dbo.[Role] (RoleId, Code, Name, Description, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('30000000-0000-0000-0000-000000000001', N'SUPER_ADMIN', N'Super Administrador', N'Administra toda la plataforma.', 1, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Code = N'COMPANY_ADMIN')
    INSERT INTO dbo.[Role] (RoleId, Code, Name, Description, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('30000000-0000-0000-0000-000000000002', N'COMPANY_ADMIN', N'Administrador de Empresa', N'Administra únicamente su empresa.', 2, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Code = N'OPERATOR')
    INSERT INTO dbo.[Role] (RoleId, Code, Name, Description, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('30000000-0000-0000-0000-000000000003', N'OPERATOR', N'Operador', N'Usuario de una Operadora de Tours.', 3, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.[Role] WHERE Code = N'RESERVANT_AGENT')
    INSERT INTO dbo.[Role] (RoleId, Code, Name, Description, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('30000000-0000-0000-0000-000000000004', N'RESERVANT_AGENT', N'Agente Reservante', N'Usuario de una Empresa Reservante.', 4, 1, 1, @System);

-- Permission (spec 3.2, nomenclatura modulo.accion)
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'company.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000001', N'company.view', N'company', N'view', N'company.view', 1, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'company.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000002', N'company.create', N'company', N'create', N'company.create', 2, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'company.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000003', N'company.update', N'company', N'update', N'company.update', 3, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'company.disable')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000004', N'company.disable', N'company', N'disable', N'company.disable', 4, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000005', N'user.view', N'user', N'view', N'user.view', 5, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000006', N'user.create', N'user', N'create', N'user.create', 6, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000007', N'user.update', N'user', N'update', N'user.update', 7, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.disable')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000008', N'user.disable', N'user', N'disable', N'user.disable', 8, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.resetPassword')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000009', N'user.resetPassword', N'user', N'resetPassword', N'user.resetPassword', 9, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'user.assignRole')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000010', N'user.assignRole', N'user', N'assignRole', N'user.assignRole', 10, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'role.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000011', N'role.view', N'role', N'view', N'role.view', 11, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'permission.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000012', N'permission.view', N'permission', N'view', N'permission.view', 12, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'permission.assign')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000013', N'permission.assign', N'permission', N'assign', N'permission.assign', 13, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000014', N'tour.view', N'tour', N'view', N'tour.view', 14, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000015', N'tour.create', N'tour', N'create', N'tour.create', 15, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000016', N'tour.update', N'tour', N'update', N'tour.update', 16, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.delete')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000017', N'tour.delete', N'tour', N'delete', N'tour.delete', 17, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.publish')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000018', N'tour.publish', N'tour', N'publish', N'tour.publish', 18, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.archive')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000019', N'tour.archive', N'tour', N'archive', N'tour.archive', 19, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000020', N'schedule.view', N'schedule', N'view', N'schedule.view', 20, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000021', N'schedule.create', N'schedule', N'create', N'schedule.create', 21, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000022', N'schedule.update', N'schedule', N'update', N'schedule.update', 22, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.delete')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000023', N'schedule.delete', N'schedule', N'delete', N'schedule.delete', 23, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.block')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000024', N'schedule.block', N'schedule', N'block', N'schedule.block', 24, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'schedule.unblock')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000025', N'schedule.unblock', N'schedule', N'unblock', N'schedule.unblock', 25, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000026', N'reservation.view', N'reservation', N'view', N'reservation.view', 26, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000027', N'reservation.create', N'reservation', N'create', N'reservation.create', 27, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000028', N'reservation.update', N'reservation', N'update', N'reservation.update', 28, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.cancel')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000029', N'reservation.cancel', N'reservation', N'cancel', N'reservation.cancel', 29, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.confirm')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000030', N'reservation.confirm', N'reservation', N'confirm', N'reservation.confirm', 30, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.reject')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000031', N'reservation.reject', N'reservation', N'reject', N'reservation.reject', 31, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.complete')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000032', N'reservation.complete', N'reservation', N'complete', N'reservation.complete', 32, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'reservation.noshow')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000033', N'reservation.noshow', N'reservation', N'noshow', N'reservation.noshow', 33, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'participant.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000034', N'participant.view', N'participant', N'view', N'participant.view', 34, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'participant.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000035', N'participant.create', N'participant', N'create', N'participant.create', 35, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'participant.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000036', N'participant.update', N'participant', N'update', N'participant.update', 36, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'participant.delete')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000037', N'participant.delete', N'participant', N'delete', N'participant.delete', 37, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'commission.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000038', N'commission.view', N'commission', N'view', N'commission.view', 38, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'commission.create')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000039', N'commission.create', N'commission', N'create', N'commission.create', 39, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'commission.update')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000040', N'commission.update', N'commission', N'update', N'commission.update', 40, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'commission.history')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000041', N'commission.history', N'commission', N'history', N'commission.history', 41, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'report.dashboard')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000042', N'report.dashboard', N'report', N'dashboard', N'report.dashboard', 42, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'report.sales')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000043', N'report.sales', N'report', N'sales', N'report.sales', 43, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'report.reservations')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000044', N'report.reservations', N'report', N'reservations', N'report.reservations', 44, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'report.commissions')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000045', N'report.commissions', N'report', N'commissions', N'report.commissions', 45, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'report.export')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000046', N'report.export', N'report', N'export', N'report.export', 46, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'audit.view')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000047', N'audit.view', N'audit', N'view', N'audit.view', 47, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'audit.export')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000048', N'audit.export', N'audit', N'export', N'audit.export', 48, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'settings.general')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000049', N'settings.general', N'settings', N'general', N'settings.general', 49, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'settings.notifications')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000050', N'settings.notifications', N'settings', N'notifications', N'settings.notifications', 50, 1, 1, @System);
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'settings.integrations')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000051', N'settings.integrations', N'settings', N'integrations', N'settings.integrations', 51, 1, 1, @System);
-- Bloque 10 (2026-12-17): manejar lo que incluyen los tours (la lista de la empresa y lo que incluye cada tour).
IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = N'tour.includes')
    INSERT INTO dbo.Permission (PermissionId, Code, Module, Action, Name, DisplayOrder, IsSystem, IsActive, CreatedBy) VALUES ('40000000-0000-0000-0000-000000000052', N'tour.includes', N'tour', N'includes', N'tour.includes', 52, 1, 1, @System);

-- RolePermission (spec 3.1 y 3.3). Super Admin recibe todos los permisos.
-- Supuesto: donde la matriz 3.3 no lista un permiso, se deriva de las funciones del rol en 3.1.
-- Decisión 2026-12-07: el administrador de empresa también puede crear, editar y cancelar reservas.
-- La API solo lo permite si su empresa es la reservante. Volver a correr este script agrega los permisos.
-- Decisión 2026-12-10: el administrador de empresa tiene commission.update para proponer, aceptar y pagar liquidaciones.
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r CROSS JOIN dbo.Permission p
WHERE r.Code = N'SUPER_ADMIN' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code IN (N'company.view',N'company.update',N'user.view',N'user.create',N'user.update',N'user.disable',N'user.resetPassword',N'user.assignRole',N'role.view',N'permission.view',N'permission.assign',N'tour.view',N'schedule.view',N'reservation.view',N'reservation.create',N'reservation.update',N'reservation.cancel',N'participant.view',N'participant.create',N'participant.update',N'participant.delete',N'commission.view',N'commission.update',N'report.dashboard',N'report.sales',N'report.reservations',N'report.commissions',N'report.export',N'audit.view',N'settings.notifications')
WHERE r.Code = N'COMPANY_ADMIN' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
-- Decisión 2026-12-29: el administrador de la operadora también confirma y rechaza reservas.
-- La API solo lo permite si su empresa es la operadora del tour.
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code IN (N'reservation.confirm',N'reservation.reject')
WHERE r.Code = N'COMPANY_ADMIN' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
-- Decisión 2026-12-17: el administrador de empresa crea, edita y elimina tours con sus horarios, y es el único que maneja
-- lo que incluyen (tour.includes). La API solo lo permite si su empresa es una operadora.
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code IN (N'tour.create',N'tour.update',N'tour.delete',N'tour.publish',N'tour.archive',N'tour.includes',N'schedule.create',N'schedule.update',N'schedule.delete',N'schedule.block',N'schedule.unblock')
WHERE r.Code = N'COMPANY_ADMIN' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
-- Bloque 12 (2026-12-30): el administrador de empresa conecta las webs de su empresa (settings.integrations).
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code = N'settings.integrations'
WHERE r.Code = N'COMPANY_ADMIN' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
-- Decisión 2026-12-29: el operador también crea reservas (directas o a nombre de una empresa aliada). Solo edita y cancela las directas.
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code IN (N'tour.view',N'tour.create',N'tour.update',N'tour.delete',N'tour.publish',N'tour.archive',N'schedule.view',N'schedule.create',N'schedule.update',N'schedule.delete',N'schedule.block',N'schedule.unblock',N'reservation.view',N'reservation.create',N'reservation.update',N'reservation.cancel',N'reservation.confirm',N'reservation.reject',N'reservation.complete',N'reservation.noshow',N'participant.view',N'participant.create',N'participant.update',N'participant.delete',N'report.dashboard')
WHERE r.Code = N'OPERATOR' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
INSERT INTO dbo.RolePermission (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId FROM dbo.[Role] r JOIN dbo.Permission p ON p.Code IN (N'tour.view',N'schedule.view',N'reservation.view',N'reservation.create',N'reservation.update',N'reservation.cancel',N'participant.view',N'participant.create',N'participant.update',N'participant.delete',N'report.dashboard')
WHERE r.Code = N'RESERVANT_AGENT' AND NOT EXISTS (SELECT 1 FROM dbo.RolePermission x WHERE x.RoleId = r.RoleId AND x.PermissionId = p.PermissionId);
GO
