using ChudoObuv.Models;
using Npgsql;

namespace ChudoObuv.Repositories;

internal static class UserRepository
{
    public static async Task<User?> FindAsync(string login)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        // Логин и роль
        const string sql = """
            SELECT u.id, concat_ws(' ', u.last_name, u.first_name, u.patronymic), r.name
            FROM public.users u JOIN public.roles r ON r.id = u.role_id
            WHERE u.login = @login
            """;
        await using var cmd = new NpgsqlCommand(sql, db);
        cmd.Parameters.AddWithValue("login", login.Trim());
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        var user = new User(reader.GetInt32(0), reader.GetString(1), reader.GetString(2));
        return user.CanOrder ? user : null;
    }
}
