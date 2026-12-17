namespace ChudoObuv.Models;

internal sealed record Order(int Id, DateTime Date, string Customer, decimal Total);

internal sealed record SizeOption(int Id, decimal Size, int Available)
{
    public override string ToString() => $"{Size:0.#}  ·  доступно {Available}";
}

internal sealed record OrderLine(int StockId, string Product, decimal Size, int Quantity, decimal Price)
{
    // Сумма за позицию
    public decimal Amount => Price * Quantity;
}
