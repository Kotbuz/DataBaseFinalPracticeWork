using ChudoObuv.Models;
using Npgsql;

namespace ChudoObuv.Repositories;

internal static class ProductRepository
{
    private const string ProductSql = """
            SELECT product_id, name, category, manufacturer, composition, image_file,
                   final_price, total_available, availability, low_stock, description
            FROM public.v_catalog
            """;

    public static async Task<List<string>> LoadCategoriesAsync(NpgsqlConnection connection, CancellationToken token)
    {
        // Включая пустые категории
        const string sql = "SELECT name FROM public.categories ORDER BY name";
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(token);
        var categories = new List<string>();
        while (await reader.ReadAsync(token))
        {
            categories.Add(reader.GetString(0));
        }
        return categories;
    }

    public static async Task<IReadOnlyList<Product>> LoadAsync(NpgsqlConnection connection, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(ProductSql + " ORDER BY product_id", connection);
        await using var reader = await command.ExecuteReaderAsync(token);
        var products = new List<Product>();
        while (await reader.ReadAsync(token))
        {
            products.Add(ReadProduct(reader));
        }

        return products;
    }

    public static async Task<Product> GetByIdAsync(int id)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(ProductSql + " WHERE product_id = @id", db);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            throw new InvalidOperationException("Модель удалена. Вернитесь в каталог и нажмите «Обновить».");

        return ReadProduct(reader);
    }

    private static Product ReadProduct(NpgsqlDataReader reader)
    {
        return new Product(
            (int)reader["product_id"],
            (string)reader["name"],
            (string)reader["category"],
            (string)reader["manufacturer"],
            (string)reader["composition"],
            reader["image_file"] as string,
            (decimal)reader["final_price"],
            (long)reader["total_available"],
            (string)reader["availability"],
            (bool)reader["low_stock"],
            (string)reader["description"]);
    }
}
