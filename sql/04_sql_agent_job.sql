/* Дополнительное задание по SQL Server Agent.
   SQL Server Express не содержит SQL Server Agent: исполняйте этот файл только
   на редакции с Agent, после создания каталога C:\SQLBackups на сервере. */
USE msdb;
GO
IF NOT EXISTS(SELECT 1 FROM dbo.sysjobs WHERE name=N'HotelDB_DailyBackup')
BEGIN
 EXEC dbo.sp_add_job @job_name=N'HotelDB_DailyBackup',@enabled=1,
  @description=N'Ежедневная полная копия HotelDB';
 EXEC dbo.sp_add_jobstep @job_name=N'HotelDB_DailyBackup',@step_name=N'Full backup',
  @subsystem=N'TSQL',@database_name=N'master',
  @command=N'BACKUP DATABASE [HotelDB] TO DISK=N''C:\SQLBackups\HotelDB_Daily.bak'' WITH INIT,CHECKSUM;';
 EXEC dbo.sp_add_schedule @schedule_name=N'HotelDB_EveryDay_0200',@freq_type=4,
  @freq_interval=1,@active_start_time=020000;
 EXEC dbo.sp_attach_schedule @job_name=N'HotelDB_DailyBackup',@schedule_name=N'HotelDB_EveryDay_0200';
 EXEC dbo.sp_add_jobserver @job_name=N'HotelDB_DailyBackup';
END;
GO
