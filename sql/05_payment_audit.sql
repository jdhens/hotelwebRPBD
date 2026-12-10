/* Только чтение. Помогает проверить суммы из отчёта перед исправлением данных. */
USE HotelDB;
GO
SELECT p.PaymentID,p.BookingID,p.PaymentDate,p.Amount,p.PaymentMethod,p.Note
FROM dbo.Payments p
ORDER BY p.BookingID,p.PaymentDate,p.PaymentID;
GO
/* Похожие записи: одинаковые бронь, сумма, способ и примечание.
   Это сигнал для проверки, а не доказательство ошибочного дублирования. */
SELECT p.BookingID,p.Amount,p.PaymentMethod,p.Note,
       COUNT(*) AS MatchingRows,MIN(p.PaymentDate) AS FirstDate,MAX(p.PaymentDate) AS LastDate
FROM dbo.Payments p
GROUP BY p.BookingID,p.Amount,p.PaymentMethod,p.Note
HAVING COUNT(*)>1
ORDER BY MatchingRows DESC,p.BookingID;
GO
