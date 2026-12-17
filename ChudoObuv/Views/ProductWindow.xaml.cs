using System.Windows;
using ChudoObuv.Models;
using ChudoObuv.Repositories;

namespace ChudoObuv.Views;

public partial class ProductWindow : Window
{
    private readonly int productId;
    private readonly List<OrderLine> cart;
    private readonly OrderRepository repository;

    internal ProductWindow(User user, int productId, List<OrderLine> cart)
    {
        InitializeComponent();
        this.productId = productId;
        this.cart = cart;
        repository = new OrderRepository(user);
    }

    private async void LoadProduct(object sender, RoutedEventArgs e)
    {
        try
        {
            // Свежая цена из БД
            DataContext = await ProductRepository.GetByIdAsync(productId);
            var options = await repository.SizesAsync(productId);
            RangeText.Text = "Размерный ряд: " + string.Join(", ", options.Select(s => s.Size.ToString("0.#")));
            Sizes.ItemsSource = options.Where(s => s.Available > 0).ToList();
            AddButton.IsEnabled = Sizes.Items.Count > 0;
            if (AddButton.IsEnabled)
                Sizes.SelectedIndex = 0;
            else
                Message.Text = "Нет доступных размеров.";
        }
        catch (Exception error)
        {
            Message.Text = Data.Database.ErrorMessage(error);
        }
    }

    private void AddToCart(object sender, RoutedEventArgs e)
    {
        if (DataContext is not Product product || Sizes.SelectedItem is not SizeOption size)
            return;
        // Та же модель и размер
        var line = cart.Find(item => item.StockId == size.Id);
        int existing = line?.Quantity ?? 0;
        if (!int.TryParse(Quantity.Text, out int count) || count < 1)
        {
            Message.Text = "Введите целое число пар больше нуля.";
            return;
        }
        if (count > size.Available - existing)
        {
            Message.Text = $"В наличии {size.Available}, в корзине {existing}. Уменьшите количество или выберите другой размер.";
            return;
        }

        if (line != null)
            cart.Remove(line);
        cart.Add(new OrderLine(size.Id, $"{product.Manufacturer} | {product.Name}", size.Size,
            existing + count, product.FinalPrice));
        DialogResult = true;
    }
}
