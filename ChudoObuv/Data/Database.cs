using System.IO;
using System.Text.Json;
using Npgsql;

namespace ChudoObuv.Data;

internal static class Database
{
    public static NpgsqlConnection CreateConnection()
    {
        // Настройки рядом с EXE
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path))
        {
            var template = Path.Combine(AppContext.BaseDirectory, "appsettings.example.json");
            File.Copy(template, path);
        }

        using var settings = JsonDocument.Parse(File.ReadAllText(path));
        var connectionString = settings.RootElement
            .GetProperty("ConnectionStrings")
            .GetProperty("DefaultConnection")
            .GetString();
        var config = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrEmpty(config.Password) || config.Password == "ТВОЙ_ПАРОЛЬ")
        {
            throw new InvalidOperationException("Укажите пароль PostgreSQL в appsettings.json и перезапустите проект.");
        }

        return new NpgsqlConnection(config.ConnectionString);
    }

    public static string ErrorMessage(Exception error, bool placingOrder = false)
    {
        // Коды PostgreSQL
        if (error is PostgresException pg)
        {
            return pg.SqlState switch
            {
                "28P01" => "Проверьте логин и пароль PostgreSQL в appsettings.json.",
                "3D000" => "База не найдена. Сверьте её имя в pgAdmin и appsettings.json.",
                "42P01" => "Не найдена таблица или представление. Проверьте схему базы по 02_schema.sql.",
                "42501" => "Недостаточно прав PostgreSQL. Проверьте пользователя в appsettings.json.",
                "23503" => "Связанные данные изменились. Обновите каталог и выберите клиента и товары заново.",
                _ => $"Ошибка PostgreSQL ({pg.SqlState}). Обновите данные и повторите действие."
            };
        }
        if (error is NpgsqlException or TimeoutException)
        {
            string message = "Нет связи с PostgreSQL. Проверьте службу, адрес и порт в appsettings.json.";
            if (placingOrder)
                message += " Перед повторным оформлением уточните у менеджера, сохранился ли заказ.";
            return message;
        }
        if (error is IOException)
            return "Не удалось прочитать appsettings.json. Проверьте файл рядом с приложением.";
        if (error is JsonException or KeyNotFoundException or ArgumentException or FormatException)
            return "Проверьте формат appsettings.json и строку ConnectionStrings → DefaultConnection.";
        if (error is InvalidCastException)
            return "Проверьте типы данных в базе по файлу 02_schema.sql.";
        if (error is UnauthorizedAccessException or InvalidOperationException)
            return error.Message;
        return "Не удалось выполнить действие. Обновите данные и повторите попытку.";
    }
}
