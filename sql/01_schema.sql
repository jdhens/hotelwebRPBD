/* HotelDB: безопасное создание схемы для новой БД или дополнение существующей.
   Выполнять в SSMS целиком. Тестовые данные не добавляются. */
IF DB_ID(N'HotelDB') IS NULL CREATE DATABASE HotelDB;
GO
USE HotelDB;
GO
IF OBJECT_ID('dbo.RoomCategories','U') IS NULL
CREATE TABLE dbo.RoomCategories (CategoryID int IDENTITY PRIMARY KEY, CategoryName nvarchar(50) NOT NULL UNIQUE,
 Description nvarchar(255) NULL, BasePrice decimal(10,2) NOT NULL CHECK(BasePrice>0));
IF OBJECT_ID('dbo.Rooms','U') IS NULL
CREATE TABLE dbo.Rooms (RoomID int IDENTITY PRIMARY KEY, RoomNumber nvarchar(10) NOT NULL UNIQUE,
 CategoryID int NOT NULL REFERENCES dbo.RoomCategories(CategoryID), Floor int NOT NULL CHECK(Floor BETWEEN 1 AND 30),
 Status nvarchar(20) NOT NULL DEFAULT 'Available' CHECK(Status IN ('Available','Occupied','Maintenance')));
IF OBJECT_ID('dbo.Guests','U') IS NULL
CREATE TABLE dbo.Guests (GuestID int IDENTITY PRIMARY KEY, FirstName nvarchar(50) NOT NULL, LastName nvarchar(50) NOT NULL,
 Phone nvarchar(20) NULL UNIQUE, Email nvarchar(100) NULL UNIQUE, PassportNumber nvarchar(20) NOT NULL UNIQUE,
 RegistrationDate date NOT NULL DEFAULT CONVERT(date,GETDATE()));
IF OBJECT_ID('dbo.Employees','U') IS NULL
CREATE TABLE dbo.Employees (EmployeeID int IDENTITY PRIMARY KEY, FullName nvarchar(100) NOT NULL,
 Position nvarchar(50) NOT NULL, Phone nvarchar(20) NULL, HireDate date NOT NULL DEFAULT CONVERT(date,GETDATE()));
IF OBJECT_ID('dbo.Services','U') IS NULL
CREATE TABLE dbo.Services (ServiceID int IDENTITY PRIMARY KEY, ServiceName nvarchar(100) NOT NULL UNIQUE,
 Price decimal(10,2) NOT NULL CHECK(Price>0));
IF OBJECT_ID('dbo.Bookings','U') IS NULL
CREATE TABLE dbo.Bookings (BookingID int IDENTITY PRIMARY KEY, GuestID int NOT NULL REFERENCES dbo.Guests(GuestID),
 RoomID int NOT NULL REFERENCES dbo.Rooms(RoomID), EmployeeID int NULL REFERENCES dbo.Employees(EmployeeID),
 CheckInDate date NOT NULL, CheckOutDate date NOT NULL, Status nvarchar(20) NOT NULL DEFAULT 'Booked'
 CHECK(Status IN ('Booked','CheckedIn','CheckedOut','Cancelled')), TotalAmount decimal(10,2) NOT NULL DEFAULT 0
 CHECK(TotalAmount>=0), CreatedAt datetime NOT NULL DEFAULT GETDATE(), CHECK(CheckOutDate>CheckInDate));
IF OBJECT_ID('dbo.BookingServices','U') IS NULL
CREATE TABLE dbo.BookingServices (BookingID int NOT NULL REFERENCES dbo.Bookings(BookingID),
 ServiceID int NOT NULL REFERENCES dbo.Services(ServiceID), Quantity int NOT NULL DEFAULT 1 CHECK(Quantity>0),
 CONSTRAINT PK_BookingServices PRIMARY KEY(BookingID,ServiceID));
IF OBJECT_ID('dbo.Payments','U') IS NULL
CREATE TABLE dbo.Payments (PaymentID int IDENTITY PRIMARY KEY, BookingID int NOT NULL REFERENCES dbo.Bookings(BookingID),
 PaymentDate datetime NOT NULL DEFAULT GETDATE(), Amount decimal(10,2) NOT NULL CHECK(Amount<>0),
 PaymentMethod nvarchar(20) NOT NULL CHECK(PaymentMethod IN ('Cash','Card','Transfer','Refund')),
 Note nvarchar(255) NULL);
GO
CREATE OR ALTER VIEW dbo.vw_BookingDetails AS
SELECT b.BookingID,g.GuestID,CONCAT(g.FirstName,N' ',g.LastName) AS GuestName,g.Phone,
 r.RoomNumber,c.CategoryName,c.BasePrice,b.CheckInDate,b.CheckOutDate,
 DATEDIFF(day,b.CheckInDate,b.CheckOutDate) AS Nights,b.Status,b.TotalAmount,e.FullName AS ProcessedBy
FROM dbo.Bookings b JOIN dbo.Guests g ON g.GuestID=b.GuestID JOIN dbo.Rooms r ON r.RoomID=b.RoomID
 JOIN dbo.RoomCategories c ON c.CategoryID=r.CategoryID LEFT JOIN dbo.Employees e ON e.EmployeeID=b.EmployeeID;
GO
CREATE OR ALTER VIEW dbo.vw_RevenueByCategory AS
SELECT c.CategoryName,COUNT(DISTINCT b.BookingID) AS BookingsCount,COALESCE(SUM(p.Amount),0) AS TotalRevenue
FROM dbo.RoomCategories c JOIN dbo.Rooms r ON r.CategoryID=c.CategoryID
 JOIN dbo.Bookings b ON b.RoomID=r.RoomID LEFT JOIN dbo.Payments p ON p.BookingID=b.BookingID
GROUP BY c.CategoryName;
GO
CREATE OR ALTER VIEW dbo.vw_RoomAvailability AS
SELECT r.RoomID,r.RoomNumber,c.CategoryName,c.BasePrice,r.Floor,r.Status
FROM dbo.Rooms r JOIN dbo.RoomCategories c ON c.CategoryID=r.CategoryID;
GO
/* Два параллельных бронирования одного номера сериализуются через блокировку Rooms.
   Обновление нескольких строк в одном операторе также проверяется. */
CREATE OR ALTER TRIGGER dbo.trg_PreventDoubleBooking ON dbo.Bookings AFTER INSERT,UPDATE AS
BEGIN
 SET NOCOUNT ON;
 DECLARE @locked int;
 SELECT @locked=COUNT(*) FROM dbo.Rooms r WITH(UPDLOCK,HOLDLOCK)
  JOIN (SELECT DISTINCT RoomID FROM inserted) i ON i.RoomID=r.RoomID;
 IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.Bookings b ON b.RoomID=i.RoomID AND b.BookingID<>i.BookingID
  WHERE i.Status IN ('Booked','CheckedIn') AND b.Status IN ('Booked','CheckedIn')
   AND i.CheckInDate<b.CheckOutDate AND i.CheckOutDate>b.CheckInDate)
  THROW 50001,N'Номер уже забронирован на указанные даты.',1;
END;
GO
/* Исправление исходного триггера: не освобождать номер, если есть другое текущее заселение.
   Maintenance задаётся вручную и не сбрасывается. */
CREATE OR ALTER TRIGGER dbo.trg_SyncRoomStatus ON dbo.Bookings AFTER INSERT,UPDATE,DELETE AS
BEGIN
 SET NOCOUNT ON;
 UPDATE r SET Status=CASE WHEN EXISTS(SELECT 1 FROM dbo.Bookings b WHERE b.RoomID=r.RoomID
  AND b.Status='CheckedIn' AND CONVERT(date,GETDATE())>=b.CheckInDate
  AND CONVERT(date,GETDATE())<b.CheckOutDate) THEN 'Occupied' ELSE 'Available' END
 FROM dbo.Rooms r JOIN (SELECT RoomID FROM inserted UNION SELECT RoomID FROM deleted) x ON x.RoomID=r.RoomID
 WHERE r.Status<>'Maintenance';
END;
GO
