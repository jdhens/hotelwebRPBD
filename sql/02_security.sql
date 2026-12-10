/* Выполнить от имени администратора SQL Server после 01_schema.sql.
   Здесь нет фиксированных паролей. Создайте LOGIN в SSMS и добавьте USER в нужную роль. */
USE HotelDB;
GO
IF DATABASE_PRINCIPAL_ID('role_Receptionist') IS NULL CREATE ROLE role_Receptionist;
IF DATABASE_PRINCIPAL_ID('role_Manager') IS NULL CREATE ROLE role_Manager;
IF DATABASE_PRINCIPAL_ID('role_Auditor') IS NULL CREATE ROLE role_Auditor;
GO
GRANT SELECT ON dbo.Guests TO role_Receptionist;
GRANT INSERT,UPDATE ON dbo.Guests TO role_Receptionist;
GRANT SELECT ON dbo.Rooms TO role_Receptionist;
GRANT SELECT ON dbo.RoomCategories TO role_Receptionist;
GRANT SELECT ON dbo.Employees TO role_Receptionist;
GRANT SELECT ON dbo.Bookings TO role_Receptionist;
GRANT INSERT,UPDATE ON dbo.Bookings TO role_Receptionist;
GRANT SELECT ON dbo.Services TO role_Receptionist;
GRANT SELECT,INSERT,UPDATE ON dbo.BookingServices TO role_Receptionist;
GRANT SELECT,INSERT ON dbo.Payments TO role_Receptionist;
GRANT SELECT ON dbo.vw_BookingDetails TO role_Receptionist;
GRANT SELECT ON dbo.vw_RoomAvailability TO role_Receptionist;
DENY DELETE ON SCHEMA::dbo TO role_Receptionist;
GO
GRANT SELECT ON SCHEMA::dbo TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.Guests TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.Rooms TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.RoomCategories TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.Employees TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.Bookings TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.Services TO role_Manager;
GRANT INSERT,UPDATE,DELETE ON dbo.BookingServices TO role_Manager;
GRANT INSERT,UPDATE ON dbo.Payments TO role_Manager;
DENY DELETE ON dbo.Payments TO role_Manager;
GO
GRANT SELECT ON dbo.vw_BookingDetails TO role_Auditor;
GRANT SELECT ON dbo.vw_RoomAvailability TO role_Auditor;
GRANT SELECT ON dbo.vw_RevenueByCategory TO role_Auditor;
GO
/* Пример привязки существующего логина (замените имя):
CREATE USER [hotel_operator] FOR LOGIN [hotel_operator];
ALTER ROLE role_Receptionist ADD MEMBER [hotel_operator];
   Для Windows: CREATE USER [COMPUTER\User] FOR LOGIN [COMPUTER\User];
   Права сервера BACKUP DATABASE и RESTORE назначаются отдельно администратором. */
