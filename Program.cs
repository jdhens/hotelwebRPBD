using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using HotelWeb;
using Microsoft.Data.SqlClient;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
var portText = Environment.GetEnvironmentVariable("HOTELWEB_PORT");
var port = int.TryParse(portText, out var configuredPort) && configuredPort is >= 1024 and <= 65535 ? configuredPort : 5077;
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        if (ctx.Response.HasStarted) throw;
        ctx.Response.StatusCode = ex is UnauthorizedAccessException ? 401 : ex is ArgumentException or SqlException or InvalidOperationException ? 400 : 500;
        await ctx.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});
app.UseDefaultFiles(); app.UseStaticFiles();
app.MapGet("/api/version", () => Results.Ok(new { release = 5 }));

app.MapPost("/api/login", (HttpContext ctx, Login input) =>
{
    if (string.IsNullOrWhiteSpace(input.Server)) throw new ArgumentException("Укажите сервер SQL Server.");
    if (!input.Windows && string.IsNullOrWhiteSpace(input.User)) throw new ArgumentException("Укажите SQL-логин.");
    var b = new SqlConnectionStringBuilder { DataSource = input.Server.Trim(), InitialCatalog = "HotelDB",
        IntegratedSecurity = input.Windows, Encrypt = true, TrustServerCertificate = true, ConnectTimeout = 5,
        ApplicationName = "HotelWeb SRS2" };
    if (!input.Windows) { b.UserID = input.User!.Trim(); b.Password = input.Password ?? ""; }
    using var c = new SqlConnection(b.ConnectionString); c.Open();
    using var cmd = new SqlCommand("SELECT USER_NAME()", c);
    var identity = cmd.ExecuteScalar()?.ToString() ?? "?";
    var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    var csrf = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    Sessions.Items[id] = new Session(b.ConnectionString, identity, csrf, DateTime.UtcNow);
    ctx.Response.Cookies.Append("hotel_session", id, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromHours(8) });
    return Results.Ok(new { identity, csrf });
});
app.MapGet("/api/me", (HttpContext ctx) => { var s = Sessions.Get(ctx); return Results.Ok(new { identity = s.Identity, csrf = s.Csrf }); });
app.MapPost("/api/logout", (HttpContext ctx) =>
{ Sessions.Get(ctx, true); Sessions.Items.TryRemove(ctx.Request.Cookies["hotel_session"]!, out _); ctx.Response.Cookies.Delete("hotel_session"); return Results.Ok(); });

app.MapGet("/api/meta", (HttpContext ctx) =>
{
    using var c = Db.Open(Sessions.Get(ctx));
    return Results.Ok(Catalog.All.Select(e => new { e.Name, e.Label, e.Keys, e.Fields,
        read = Db.Permission(c, e, "SELECT"), insert = Db.Permission(c, e, "INSERT"),
        update = Db.Permission(c, e, "UPDATE"), delete = Db.Permission(c, e, "DELETE") }).ToArray());
});
app.MapGet("/api/lookups/{table}", (HttpContext ctx, string table) =>
{
    var e = Catalog.Get(table); using var c = Db.Open(Sessions.Get(ctx));
    if (!Db.Permission(c, e, "SELECT")) throw new UnauthorizedAccessException("Нет права чтения справочника.");
    var label = e.Name switch { "Guests" => "CONCAT(FirstName,N' ',LastName)", "Rooms" => "RoomNumber",
        "Employees" => "FullName", "Bookings" => "CONVERT(nvarchar(20),BookingID)", "Services" => "ServiceName", _ => "CategoryName" };
    return Results.Ok(Db.Query(c, $"SELECT TOP (1000) [{e.Keys[0]}] AS Id,{label} AS Label FROM dbo.[{e.Name}] ORDER BY Label"));
});
app.MapGet("/api/entities/{table}", (HttpContext ctx, string table, string? q) =>
{
    var e = Catalog.Get(table); using var c = Db.Open(Sessions.Get(ctx));
    if (!Db.Permission(c, e, "SELECT")) throw new UnauthorizedAccessException("Нет права чтения таблицы.");
    var cols = e.Keys.Concat(e.Fields.Select(f => f.Name)).Distinct().ToArray();
    var sql = $"SELECT TOP (500) {string.Join(',', cols.Select(n => $"[{n}]"))} FROM dbo.[{e.Name}]";
    if (!string.IsNullOrWhiteSpace(q)) sql += " WHERE " + string.Join(" OR ", cols.Select(n => $"CONVERT(nvarchar(255),[{n}]) LIKE @q"));
    sql += $" ORDER BY [{e.Keys[0]}] DESC";
    var term = q?.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") ?? "";
    return Results.Ok(Db.Query(c, sql, new SqlParameter("@q", "%" + term + "%")));
});
app.MapPost("/api/entities/{table}", (HttpContext ctx, string table, JsonElement body) =>
{
    var e = Catalog.Get(table); using var c = Db.Open(Sessions.Get(ctx, true));
    if (!Db.Permission(c, e, "INSERT")) throw new UnauthorizedAccessException("Нет права добавления.");
    var v = Db.Validate(e, body); Db.CheckBusiness(c, e, v, null);
    using var cmd = c.CreateCommand();
    cmd.CommandText = $"INSERT INTO dbo.[{e.Name}] ({string.Join(',', e.Fields.Select(f => $"[{f.Name}]"))}) VALUES ({string.Join(',', e.Fields.Select((_, i) => $"@p{i}"))})";
    for (int i = 0; i < e.Fields.Length; i++) cmd.Parameters.AddWithValue("@p" + i, v[e.Fields[i].Name]);
    cmd.ExecuteNonQuery(); return Results.Ok(new { saved = true });
});
app.MapPut("/api/entities/{table}/{id}", (HttpContext ctx, string table, string id, JsonElement body) =>
{
    var e = Catalog.Get(table); using var c = Db.Open(Sessions.Get(ctx, true));
    if (!Db.Permission(c, e, "UPDATE")) throw new UnauthorizedAccessException("Нет права изменения.");
    var keys = Db.ParseKeys(e, id); var v = Db.Validate(e, body); Db.CheckBusiness(c, e, v, keys);
    var editable = e.Fields.Where(f => !e.Keys.Contains(f.Name)).ToArray();
    using var cmd = c.CreateCommand();
    cmd.CommandText = $"UPDATE dbo.[{e.Name}] SET {string.Join(',', editable.Select((f, i) => $"[{f.Name}]=@p{i}"))} WHERE {Db.Where(e)}";
    for (int i = 0; i < editable.Length; i++) cmd.Parameters.AddWithValue("@p" + i, v[editable[i].Name]);
    Db.AddKeys(cmd, keys);
    if (cmd.ExecuteNonQuery() != 1) throw new ArgumentException("Запись не найдена.");
    return Results.Ok(new { saved = true });
});
app.MapDelete("/api/entities/{table}/{id}", (HttpContext ctx, string table, string id) =>
{
    var e = Catalog.Get(table); using var c = Db.Open(Sessions.Get(ctx, true));
    if (!Db.Permission(c, e, "DELETE")) throw new UnauthorizedAccessException("Нет права удаления.");
    using var cmd = c.CreateCommand(); cmd.CommandText = $"DELETE FROM dbo.[{e.Name}] WHERE {Db.Where(e)}";
    Db.AddKeys(cmd, Db.ParseKeys(e, id));
    if (cmd.ExecuteNonQuery() != 1) throw new ArgumentException("Запись не найдена.");
    return Results.Ok(new { deleted = true });
});
app.MapGet("/api/reports/{name}", (HttpContext ctx, string name) =>
{
    using var c = Db.Open(Sessions.Get(ctx));
    var sql = name switch
    {
        "bookings" => "SELECT TOP (500) BookingID,GuestName,RoomNumber,CategoryName,CheckInDate,CheckOutDate,Status,TotalAmount FROM dbo.vw_BookingDetails ORDER BY CheckInDate DESC",
        "revenue" => "SELECT c.CategoryName,COUNT(DISTINCT b.BookingID) AS BookingsCount,COALESCE(SUM(p.Amount),0) AS TotalRevenue FROM dbo.RoomCategories c LEFT JOIN dbo.Rooms r ON r.CategoryID=c.CategoryID LEFT JOIN dbo.Bookings b ON b.RoomID=r.RoomID LEFT JOIN dbo.Payments p ON p.BookingID=b.BookingID GROUP BY c.CategoryName ORDER BY TotalRevenue DESC",
        "balance" => "WITH cash AS (SELECT BookingID,COUNT(*) AS PaymentCount,COALESCE(SUM(CASE WHEN Amount>0 THEN Amount ELSE 0 END),0) AS PaymentsReceived,COALESCE(SUM(CASE WHEN Amount<0 THEN -Amount ELSE 0 END),0) AS Refunds FROM dbo.Payments GROUP BY BookingID) SELECT TOP (500) b.BookingID,b.Status,b.TotalAmount,COALESCE(c.PaymentCount,0) AS PaymentCount,COALESCE(c.PaymentsReceived,0) AS PaymentsReceived,COALESCE(c.Refunds,0) AS Refunds,COALESCE(c.PaymentsReceived,0)-COALESCE(c.Refunds,0) AS NetPaid,CASE WHEN b.Status='Cancelled' THEN 0 WHEN b.TotalAmount>COALESCE(c.PaymentsReceived,0)-COALESCE(c.Refunds,0) THEN b.TotalAmount-COALESCE(c.PaymentsReceived,0)+COALESCE(c.Refunds,0) ELSE 0 END AS AmountDue,CASE WHEN COALESCE(c.PaymentsReceived,0)-COALESCE(c.Refunds,0)>CASE WHEN b.Status='Cancelled' THEN 0 ELSE b.TotalAmount END THEN COALESCE(c.PaymentsReceived,0)-COALESCE(c.Refunds,0)-CASE WHEN b.Status='Cancelled' THEN 0 ELSE b.TotalAmount END ELSE 0 END AS Overpaid,CASE WHEN COALESCE(c.Refunds,0)>COALESCE(c.PaymentsReceived,0) THEN N'Возврат больше оплат' WHEN COALESCE(c.PaymentsReceived,0)-COALESCE(c.Refunds,0)>CASE WHEN b.Status='Cancelled' THEN 0 ELSE b.TotalAmount END THEN N'Переплата' ELSE N'' END AS PaymentIssue FROM dbo.Bookings b LEFT JOIN cash c ON c.BookingID=b.BookingID ORDER BY b.BookingID DESC",
        "payments" => "SELECT TOP (500) PaymentID,BookingID,PaymentDate,Amount,PaymentMethod,Note FROM dbo.Payments ORDER BY PaymentID DESC",
        _ => throw new ArgumentException("Неизвестный отчёт.")
    };
    return Results.Ok(Db.Query(c, sql));
});
app.MapPost("/api/backup/{action}", (HttpContext ctx, string action, BackupRequest input) =>
{
    var s = Sessions.Get(ctx, true); Db.CheckBackupPath(input.Path);
    using var c = Db.Open(s);
    var sql = action switch { "create" => "BACKUP DATABASE [HotelDB] TO DISK=@path WITH INIT,CHECKSUM,STATS=10",
        "verify" => "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", _ => throw new ArgumentException("Неизвестное действие.") };
    using var cmd = new SqlCommand(sql, c) { CommandTimeout = 300 };
    cmd.Parameters.AddWithValue("@path", input.Path.Trim()); cmd.ExecuteNonQuery();
    return Results.Ok(new { message = action == "create" ? "Копия создана." : "Копия проверена." });
});
app.MapPost("/api/restore-test", (HttpContext ctx, BackupRequest input) =>
{
    var s = Sessions.Get(ctx, true); Db.CheckBackupPath(input.Path);
    var b = new SqlConnectionStringBuilder(s.ConnectionString) { InitialCatalog = "master" };
    using var c = new SqlConnection(b.ConnectionString); c.Open();
    using (var check = new SqlCommand("SELECT DB_ID(N'HotelDB_RestoreTest')", c))
        if (check.ExecuteScalar() != DBNull.Value) throw new InvalidOperationException("HotelDB_RestoreTest уже существует.");
    var files = Db.Query(c, "RESTORE FILELISTONLY FROM DISK=@path", new SqlParameter("@path", input.Path.Trim()));
    var data = files.FirstOrDefault(r => r["Type"]?.ToString() == "D") ?? throw new ArgumentException("Нет файла данных.");
    var log = files.FirstOrDefault(r => r["Type"]?.ToString() == "L") ?? throw new ArgumentException("Нет файла журнала.");
    using var dir = new SqlCommand("SELECT CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultDataPath'))", c);
    var folder = dir.ExecuteScalar()?.ToString();
    if (string.IsNullOrWhiteSpace(folder)) throw new InvalidOperationException("Не найден каталог SQL Server.");
    static string Quote(string x) => "N'" + x.Replace("'", "''") + "'";
    var sql = $"RESTORE DATABASE [HotelDB_RestoreTest] FROM DISK=@path WITH MOVE {Quote(data["LogicalName"]!.ToString()!)} TO {Quote(Path.Combine(folder, "HotelDB_RestoreTest.mdf"))}, MOVE {Quote(log["LogicalName"]!.ToString()!)} TO {Quote(Path.Combine(folder, "HotelDB_RestoreTest_log.ldf"))}, CHECKSUM, RECOVERY";
    using var cmd = new SqlCommand(sql, c) { CommandTimeout = 300 };
    cmd.Parameters.AddWithValue("@path", input.Path.Trim()); cmd.ExecuteNonQuery();
    return Results.Ok(new { message = "Создана отдельная база HotelDB_RestoreTest." });
});
app.Run();

record Login(string Server, bool Windows, string? User, string? Password);
record BackupRequest(string Path);
record Session(string ConnectionString, string Identity, string Csrf, DateTime Created);
static class Sessions
{
    public static readonly ConcurrentDictionary<string, Session> Items = new();
    public static Session Get(HttpContext ctx, bool mutation = false)
    {
        var id = ctx.Request.Cookies["hotel_session"];
        if (id is null || !Items.TryGetValue(id, out var s) || DateTime.UtcNow - s.Created > TimeSpan.FromHours(8))
            throw new UnauthorizedAccessException("Войдите заново.");
        if (mutation && ctx.Request.Headers["X-Hotel-CSRF"] != s.Csrf) throw new UnauthorizedAccessException("Ошибка проверки запроса.");
        return s;
    }
}
static class Db
{
    public static SqlConnection Open(Session s) { var c = new SqlConnection(s.ConnectionString); c.Open(); return c; }
    public static bool Permission(SqlConnection c, Entity e, string op)
    {
        using var cmd = new SqlCommand("SELECT HAS_PERMS_BY_NAME(@name,'OBJECT',@op)", c);
        cmd.Parameters.AddWithValue("@name", "dbo." + e.Name); cmd.Parameters.AddWithValue("@op", op);
        var x = cmd.ExecuteScalar(); return x != DBNull.Value && Convert.ToInt32(x) == 1;
    }
    public static List<Dictionary<string, object?>> Query(SqlConnection c, string sql, params SqlParameter[] args)
    {
        using var cmd = new SqlCommand(sql, c); cmd.Parameters.AddRange(args);
        using var reader = cmd.ExecuteReader(); var rows = new List<Dictionary<string, object?>>();
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }
    public static Dictionary<string, object> Validate(Entity e, JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) throw new ArgumentException("Неверные данные формы.");
        var v = new Dictionary<string, object>();
        foreach (var f in e.Fields)
        {
            var raw = body.TryGetProperty(f.Name, out var element) ? element.ToString().Trim() : "";
            if (raw == "") { if (f.Required) throw new ArgumentException($"Заполните «{f.Label}»."); v[f.Name] = DBNull.Value; continue; }
            if (f.Kind is "text" or "email" && raw.Length > f.Max) throw new ArgumentException($"«{f.Label}»: слишком длинное значение.");
            v[f.Name] = f.Kind switch
            {
                "lookup" or "positive" => int.TryParse(raw, out var n) && n > 0 ? n : throw new ArgumentException($"«{f.Label}»: нужно положительное целое число."),
                "floor" => int.TryParse(raw, out var n) && n is >= 1 and <= 30 ? n : throw new ArgumentException("Этаж должен быть от 1 до 30."),
                "money" => decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m >= 0 ? m : throw new ArgumentException($"«{f.Label}»: неверная сумма."),
                "signedmoney" => decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m != 0 ? m : throw new ArgumentException("Сумма платежа не может быть нулём."),
                "date" or "datetime" => DateTime.TryParse(raw, out var d) ? d : throw new ArgumentException($"«{f.Label}»: неверная дата."),
                "choice" => f.Choices!.Split('|').Contains(raw) ? raw : throw new ArgumentException($"«{f.Label}»: неверный вариант."),
                "email" => raw.Contains('@') && raw.Contains('.') ? raw : throw new ArgumentException("Неверный Email."),
                _ => raw
            };
        }
        return v;
    }
    public static int[] ParseKeys(Entity e, string id)
    {
        var parts = id.Split(',');
        if (parts.Length != e.Keys.Length || parts.Any(p => !int.TryParse(p, out var n) || n <= 0)) throw new ArgumentException("Неверный ключ записи.");
        return parts.Select(int.Parse).ToArray();
    }
    public static string Where(Entity e) => string.Join(" AND ", e.Keys.Select((k, i) => $"[{k}]=@k{i}"));
    public static void AddKeys(SqlCommand cmd, int[] keys) { for (int i = 0; i < keys.Length; i++) cmd.Parameters.AddWithValue("@k" + i, keys[i]); }
    public static void CheckBackupPath(string path) { if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Укажите полный путь к .bak на сервере."); }
    public static void CheckBusiness(SqlConnection c, Entity e, Dictionary<string, object> v, int[]? keys)
    {
        if (e.Name == "Bookings")
        {
            var start = (DateTime)v["CheckInDate"]; var end = (DateTime)v["CheckOutDate"];
            if (end <= start) throw new ArgumentException("Выезд должен быть позже заезда.");
            var room = Query(c, "SELECT r.Status,c.BasePrice FROM dbo.Rooms r JOIN dbo.RoomCategories c ON c.CategoryID=r.CategoryID WHERE r.RoomID=@room", new SqlParameter("@room", v["RoomID"]));
            if (room.Count == 0) throw new ArgumentException("Номер не найден.");
            if (room[0]["Status"]?.ToString() == "Maintenance" && v["Status"].ToString() is "Booked" or "CheckedIn") throw new ArgumentException("Номер на обслуживании.");
            if (keys is null && (decimal)v["TotalAmount"] == 0) v["TotalAmount"] = (decimal)room[0]["BasePrice"]! * (end - start).Days;
            if (v["Status"].ToString() is "Booked" or "CheckedIn")
            {
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.Bookings WHERE RoomID=@room AND BookingID<>@id AND Status IN ('Booked','CheckedIn') AND @start<CheckOutDate AND @end>CheckInDate", c);
                cmd.Parameters.AddWithValue("@room", v["RoomID"]); cmd.Parameters.AddWithValue("@id", keys is null ? -1 : keys[0]);
                cmd.Parameters.AddWithValue("@start", start); cmd.Parameters.AddWithValue("@end", end);
                if (Convert.ToInt32(cmd.ExecuteScalar()) > 0) throw new ArgumentException("Номер уже занят на эти даты.");
            }
        }
        if (e.Name == "Payments")
        {
            var amount = (decimal)v["Amount"]; var method = v["PaymentMethod"].ToString();
            if (amount < 0 && method != "Refund" || amount > 0 && method == "Refund") throw new ArgumentException("Возврат должен быть отрицательным, обычный платёж — положительным.");
        }
    }
}
