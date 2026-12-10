namespace HotelWeb;

public record Field(string Name, string Label, string Kind = "text", bool Required = true, string? Lookup = null, string? Choices = null, int Max = 255);
public record Entity(string Name, string Label, string[] Keys, Field[] Fields);

public static class Catalog
{
    public static readonly Entity[] All =
    [
        new("Guests","Гости",["GuestID"],[new("FirstName","Имя",Max:50),new("LastName","Фамилия",Max:50),new("Phone","Телефон",Required:false,Max:20),new("Email","Email","email",false,Max:100),new("PassportNumber","Паспорт",Max:20)]),
        new("RoomCategories","Категории",["CategoryID"],[new("CategoryName","Категория",Max:50),new("Description","Описание",Required:false),new("BasePrice","Цена за ночь","money")]),
        new("Rooms","Номера",["RoomID"],[new("RoomNumber","Номер",Max:10),new("CategoryID","Категория","lookup",Lookup:"RoomCategories"),new("Floor","Этаж","floor"),new("Status","Состояние","choice",Choices:"Available|Occupied|Maintenance")]),
        new("Employees","Сотрудники",["EmployeeID"],[new("FullName","ФИО",Max:100),new("Position","Должность",Max:50),new("Phone","Телефон",Required:false,Max:20),new("HireDate","Дата приёма","date")]),
        new("Bookings","Бронирования",["BookingID"],[new("GuestID","Гость","lookup",Lookup:"Guests"),new("RoomID","Номер","lookup",Lookup:"Rooms"),new("EmployeeID","Сотрудник","lookup",false,"Employees"),new("CheckInDate","Заезд","date"),new("CheckOutDate","Выезд","date"),new("Status","Статус","choice",Choices:"Booked|CheckedIn|CheckedOut|Cancelled"),new("TotalAmount","Итого","money")]),
        new("Services","Услуги",["ServiceID"],[new("ServiceName","Услуга",Max:100),new("Price","Цена","money")]),
        new("BookingServices","Услуги брони",["BookingID","ServiceID"],[new("BookingID","Бронирование","lookup",Lookup:"Bookings"),new("ServiceID","Услуга","lookup",Lookup:"Services"),new("Quantity","Количество","positive")]),
        new("Payments","Платежи",["PaymentID"],[new("BookingID","Бронирование","lookup",Lookup:"Bookings"),new("PaymentDate","Дата платежа","datetime"),new("Amount","Сумма","signedmoney"),new("PaymentMethod","Способ","choice",Choices:"Cash|Card|Transfer|Refund"),new("Note","Примечание",Required:false)])
    ];
    public static Entity Get(string name) => All.FirstOrDefault(e => e.Name.Equals(name,StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("Неизвестная таблица.");
}
