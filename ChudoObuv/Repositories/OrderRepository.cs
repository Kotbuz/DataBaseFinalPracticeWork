using ChudoObuv.Models;
using Npgsql;

namespace ChudoObuv.Repositories;

internal sealed class OrderRepository(User user)
{
    private async Task CheckAccess(NpgsqlConnection db, bool allowed)
    {
        if (!allowed)
            throw new UnauthorizedAccessException("Недостаточно прав для этого действия.");

        // Сверка роли с БД
        const string sql = """
            SELECT r.name FROM public.users u JOIN public.roles r ON r.id = u.role_id
            WHERE u.id = @id FOR SHARE OF u, r
            """;
        await using var cmd = new NpgsqlCommand(sql, db);
        cmd.Parameters.AddWithValue("id", user.Id);
        string? role = await cmd.ExecuteScalarAsync() as string;
        if (role != user.Role)
            throw new UnauthorizedAccessException("Права изменились. Выйдите и войдите заново.");
    }

    public async Task<List<SizeOption>> SizesAsync(int productId)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await CheckAccess(db, user.CanOrder);
        const string sql = """
            SELECT i.id, s.size_value, i.available FROM public.stock_items i
            JOIN public.sizes s ON s.id = i.size_id
            WHERE i.product_id = @id ORDER BY s.size_value
            """;
        await using var cmd = new NpgsqlCommand(sql, db);
        cmd.Parameters.AddWithValue("id", productId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var result = new List<SizeOption>();
        while (await reader.ReadAsync())
        {
            result.Add(new SizeOption((int)reader["id"], (decimal)reader["size_value"], (int)reader["available"]));
        }
        return result;
    }

    public async Task<int> AvailableAsync(int stockId)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await CheckAccess(db, user.CanOrder);
        await using var cmd = new NpgsqlCommand("SELECT available FROM public.stock_items WHERE id = @id", db);
        cmd.Parameters.AddWithValue("id", stockId);
        var available = await cmd.ExecuteScalarAsync();
        return Convert.ToInt32(available);
    }

    public async Task<List<Order>> OrdersAsync()
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await CheckAccess(db, user.CanManage);
        const string sql = """
            SELECT order_id, order_date, customer_name, total_amount
            FROM public.v_orders ORDER BY order_date DESC, order_id DESC
            """;
        await using var cmd = new NpgsqlCommand(sql, db);
        await using var reader = await cmd.ExecuteReaderAsync();
        var result = new List<Order>();
        while (await reader.ReadAsync())
        {
            result.Add(new Order(
                (int)reader["order_id"],
                reader.GetDateTime(reader.GetOrdinal("order_date")),
                (string)reader["customer_name"],
                (decimal)reader["total_amount"]));
        }
        return result;
    }

    public async Task<List<OrderLine>> LinesAsync(int orderId)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await CheckAccess(db, user.CanManage);
        const string sql = """
            SELECT i.stock_item_id, m.name || ' | ' || p.name AS model, s.size_value, i.quantity, i.unit_price
            FROM public.order_items i
            JOIN public.stock_items st ON st.id = i.stock_item_id
            JOIN public.sizes s ON s.id = st.size_id
            JOIN public.products p ON p.id = st.product_id
            JOIN public.manufacturers m ON m.id = p.manufacturer_id
            WHERE i.order_id = @id ORDER BY i.stock_item_id
            """;
        await using var cmd = new NpgsqlCommand(sql, db);
        cmd.Parameters.AddWithValue("id", orderId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var result = new List<OrderLine>();
        while (await reader.ReadAsync())
        {
            result.Add(new OrderLine(
                (int)reader["stock_item_id"],
                (string)reader["model"],
                (decimal)reader["size_value"],
                (int)reader["quantity"],
                (decimal)reader["unit_price"]));
        }
        return result;
    }

    public async Task<int> CreateAsync(IReadOnlyList<OrderLine> lines, int customerId)
    {
        if (lines.Count == 0 || lines.Any(line => line.Quantity <= 0))
            throw new InvalidOperationException("Добавьте в заказ хотя бы одну пару.");

        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();

        // Весь заказ целиком
        await using var transaction = await db.BeginTransactionAsync();
        bool ownOrder = user.Id == customerId;
        await CheckAccess(db, user.CanOrder && (ownOrder || user.CanManage));

        int orderId = await InsertOrderAsync(db, customerId);

        // Единый порядок блокировок
        foreach (var line in lines.OrderBy(item => item.StockId))
        {
            int productId = await ReserveStockAsync(db, line);
            await InsertLineAsync(db, orderId, productId, line);
        }

        await transaction.CommitAsync();
        return orderId;
    }

    private static async Task<int> InsertOrderAsync(NpgsqlConnection db, int customerId)
    {
        await using var create = new NpgsqlCommand(
            "INSERT INTO public.orders(customer_id) VALUES (@customer) RETURNING id", db);
        create.Parameters.AddWithValue("customer", customerId);
        return Convert.ToInt32(await create.ExecuteScalarAsync());
    }

    private static async Task<int> ReserveStockAsync(NpgsqlConnection db, OrderLine line)
    {
        // Списываем только при наличии
        const string reserveSql = """
            UPDATE public.stock_items SET available = available - @qty
            WHERE id = @stock AND available >= @qty RETURNING product_id
            """;
        await using var reserve = new NpgsqlCommand(reserveSql, db);
        reserve.Parameters.AddWithValue("stock", line.StockId);
        reserve.Parameters.AddWithValue("qty", line.Quantity);
        if (await reserve.ExecuteScalarAsync() is not int productId)
            throw new InvalidOperationException($"{line.Product}, размер {line.Size:0.#}. Недостаточно пар. Уменьшите количество или уберите позицию.");

        return productId;
    }

    private static async Task InsertLineAsync(NpgsqlConnection db, int orderId, int productId, OrderLine line)
    {
        // Сверка цены перед записью
        const string addSql = """
            INSERT INTO public.order_items(order_id, stock_item_id, quantity, unit_price)
            SELECT @order, @stock, @qty, final_price FROM public.v_catalog
            WHERE product_id = @product AND final_price = @price
            """;
        await using var add = new NpgsqlCommand(addSql, db);
        add.Parameters.AddWithValue("order", orderId);
        add.Parameters.AddWithValue("stock", line.StockId);
        add.Parameters.AddWithValue("qty", line.Quantity);
        add.Parameters.AddWithValue("product", productId);
        add.Parameters.AddWithValue("price", line.Price);
        if (await add.ExecuteNonQueryAsync() != 1)
            throw new InvalidOperationException($"{line.Product}, размер {line.Size:0.#}. Цена изменилась. Уберите позицию, обновите каталог и добавьте товар заново.");
    }

    public async Task<Dictionary<int, string>> CustomersAsync()
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await CheckAccess(db, user.CanManage);
        await using var cmd = new NpgsqlCommand(
            "SELECT id, concat_ws(' ', last_name, first_name, patronymic) FROM public.users ORDER BY last_name, first_name, patronymic", db);
        await using var reader = await cmd.ExecuteReaderAsync();
        var customers = new Dictionary<int, string>();
        while (await reader.ReadAsync())
            customers.Add(reader.GetInt32(0), reader.GetString(1));
        return customers;
    }

    public async Task ChangeDateAsync(int id, DateTime date)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await using var transaction = await db.BeginTransactionAsync();
        await CheckAccess(db, user.CanEdit);
        await using var cmd = new NpgsqlCommand("UPDATE public.orders SET order_date = @date WHERE id = @id", db);
        cmd.Parameters.AddWithValue("date", DateOnly.FromDateTime(date));
        cmd.Parameters.AddWithValue("id", id);
        if (await cmd.ExecuteNonQueryAsync() != 1)
            throw new InvalidOperationException("Заказ уже удалён.");
        await transaction.CommitAsync();
    }

    public async Task DeleteAsync(int orderId, int? stockId = null)
    {
        await using var db = Data.Database.CreateConnection();
        await db.OpenAsync();
        await using var transaction = await db.BeginTransactionAsync();
        bool wholeOrder = stockId == null;
        bool allowed = wholeOrder ? user.CanManage : user.CanEdit;
        await CheckAccess(db, allowed);

        // Блокировка на время удаления
        await using var locked = new NpgsqlCommand("SELECT id FROM public.orders WHERE id = @id FOR UPDATE", db);
        locked.Parameters.AddWithValue("id", orderId);
        if (await locked.ExecuteScalarAsync() == null)
            throw new InvalidOperationException("Заказ уже удалён.");

        await ReturnStockAsync(db, orderId, stockId);

        if (wholeOrder)
        {
            await using var delete = new NpgsqlCommand("DELETE FROM public.orders WHERE id = @id", db);
            delete.Parameters.AddWithValue("id", orderId);
            await delete.ExecuteNonQueryAsync();
        }
        else
        {
            // Пустой заказ нельзя сохранить
            await using var remaining = new NpgsqlCommand(
                "SELECT 1 FROM public.order_items WHERE order_id = @id LIMIT 1", db);
            remaining.Parameters.AddWithValue("id", orderId);
            if (await remaining.ExecuteScalarAsync() == null)
                throw new InvalidOperationException("Нельзя оставить пустой заказ. Удалите заказ целиком.");
        }

        await transaction.CommitAsync();
    }

    private static async Task ReturnStockAsync(NpgsqlConnection db, int orderId, int? stockId)
    {
        // Возврат удалённых пар
        const string sql = """
            WITH removed AS (
                DELETE FROM public.order_items
                WHERE order_id = @id AND (@stock IS NULL OR stock_item_id = @stock)
                RETURNING stock_item_id, quantity
            )
            UPDATE public.stock_items s SET available = s.available + r.quantity
            FROM removed r WHERE s.id = r.stock_item_id
            """;
        await using var remove = new NpgsqlCommand(sql, db);
        remove.Parameters.AddWithValue("id", orderId);
        remove.Parameters.AddWithValue("stock", NpgsqlTypes.NpgsqlDbType.Integer, (object?)stockId ?? DBNull.Value);
        if (await remove.ExecuteNonQueryAsync() == 0 && stockId != null)
            throw new InvalidOperationException("Позиция уже удалена.");
    }
}
