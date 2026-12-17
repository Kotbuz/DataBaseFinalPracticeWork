using ChudoObuv.Data;
using ChudoObuv.Models;
using ChudoObuv.Repositories;

namespace ChudoObuv.ViewModels;

internal sealed class CatalogViewModel
{
    public IReadOnlyList<Product> Products { get; private set; } = [];
    public IReadOnlyList<string> Categories { get; private set; } = [];
    public string Status { get; private set; } = "";

    public async Task RefreshAsync(CancellationToken token)
    {
        Products = [];
        Categories = [];

        try
        {
            await using var connection = Database.CreateConnection();
            await connection.OpenAsync(token);
            Categories = await ProductRepository.LoadCategoriesAsync(connection, token);
            Products = await ProductRepository.LoadAsync(connection, token);
            Status = Products.Count == 0 ? "В каталоге пока нет товаров" : $"Моделей в каталоге: {Products.Count}";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Status = "Загрузка отменена.";
        }
        catch (Exception error)
        {
            Status = Database.ErrorMessage(error);
        }
    }
}
