/* Восстановление для лабораторной работы. Выполняйте в SSMS после проверки пути.
   ВАЖНО: SQL Server читает путь на сервере, а не на клиентском компьютере. */
USE master;
GO
RESTORE VERIFYONLY FROM DISK=N'C:\SQLBackups\HotelDB.bak' WITH CHECKSUM;
GO
/* Посмотрите логические имена файлов в копии: */
RESTORE FILELISTONLY FROM DISK=N'C:\SQLBackups\HotelDB.bak';
GO
/* Для учебной проверки восстановите в отдельную БД. Подставьте LogicalName из
   FILELISTONLY и пути, доступные серверу. Никакая существующая БД не заменяется.
RESTORE DATABASE HotelDB_RestoreTest FROM DISK=N'C:\SQLBackups\HotelDB.bak'
 WITH MOVE N'HotelDB' TO N'C:\SQLData\HotelDB_RestoreTest.mdf',
      MOVE N'HotelDB_log' TO N'C:\SQLData\HotelDB_RestoreTest_log.ldf',
      RECOVERY, CHECKSUM;
SELECT COUNT(*) AS Guests FROM HotelDB_RestoreTest.dbo.Guests;
*/
