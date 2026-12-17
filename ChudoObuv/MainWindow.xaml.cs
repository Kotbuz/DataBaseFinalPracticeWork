using System.Windows;
using System.Windows.Input;
using ChudoObuv.Models;
using ChudoObuv.Repositories;
using ChudoObuv.Views;
using ChudoObuv.ViewModels;

namespace ChudoObuv;

public partial class MainWindow : Window
{
    private readonly CatalogViewModel catalog = new();
    private readonly CancellationTokenSource lifetime = new();
    private User? user;
    private readonly List<OrderLine> cart = [];

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void RefreshCatalog(object sender, RoutedEventArgs e)
    {
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (!RefreshButton.IsEnabled)
            return;

        RefreshButton.IsEnabled = false;
        Cards.ItemsSource = null;
        NoMatches.Visibility = Visibility.Collapsed;
        CatalogStatus.Text = "Загружаем каталог…";
        await catalog.RefreshAsync(lifetime.Token);
        RefreshButton.IsEnabled = true;

        // Сохраняем фильтр
        var previous = Category.SelectedItem as string;
        var categories = new List<string> { "Все категории" };
        categories.AddRange(catalog.Categories);
        Category.ItemsSource = categories;
        Category.SelectedItem = previous;
        if (Category.SelectedIndex < 0)
            Category.SelectedIndex = 0;
        ApplyFilters();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
            ApplyFilters();
    }

    private void ApplyFilters()
    {
        var products = catalog.Products;
        if (user?.CanOrder == true)
            products = FilterProducts(products);

        Cards.ItemsSource = products;
        int shown = Cards.Items.Count;
        int total = catalog.Products.Count;
        CatalogStatus.Text = shown < total ? $"Найдено моделей: {shown} из {total}" : catalog.Status;
        NoMatches.Visibility = shown == 0 && total > 0 ? Visibility.Visible : Visibility.Collapsed;
        Scroll.ScrollToTop();
    }

    private List<Product> FilterProducts(IEnumerable<Product> products)
    {
        // Поиск без учёта регистра
        string query = Search.Text.Trim();
        if (query.Length > 0)
        {
            products = products.Where(p => p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || p.Description.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        if (Category.SelectedIndex > 0 && Category.SelectedItem is string category)
            products = products.Where(p => p.Category == category);

        // Сортировка после фильтра
        if (Sort.SelectedIndex == 1)
            products = products.OrderBy(p => p.FinalPrice);
        else if (Sort.SelectedIndex == 2)
            products = products.OrderByDescending(p => p.FinalPrice);

        return products.ToList();
    }

    private void LoginKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            SignIn(sender, e);
    }

    private async void SignIn(object sender, RoutedEventArgs e)
    {
        if (!Guest.IsEnabled || user != null)
            return;
        if (string.IsNullOrWhiteSpace(Login.Text))
        {
            Login.Focus();
            MessageBox.Show(this, "Введите логин из списка пользователей.", "Вход", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Guest.IsEnabled = false;
        try
        {
            var account = await UserRepository.FindAsync(Login.Text);
            if (!IsLoaded)
                return;
            if (account == null)
            {
                MessageBox.Show(this, "Логин не найден или роль недоступна. Проверьте написание и регистр букв.",
                    "Ошибка входа", MessageBoxButton.OK, MessageBoxImage.Warning);
                Login.SelectAll();
                return;
            }
            SetUser(account);
        }
        catch (Exception error)
        {
            if (IsLoaded)
                MessageBox.Show(this, Data.Database.ErrorMessage(error),
                    "Ошибка входа", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Guest.IsEnabled = true;
            if (user == null)
                Login.Focus();
        }
    }

    private void SignOut(object sender, RoutedEventArgs e)
    {
        if (cart.Count > 0)
        {
            var answer = MessageBox.Show(this, "При выходе корзина очистится. Продолжить?",
                "Выход", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
                return;
        }
        SetUser(null);
    }

    private void SetUser(User? account)
    {
        user = account;
        Login.Clear();
        cart.Clear();
        Basket.Content = "Корзина";
        FullName.Text = user?.FullName;
        Role.Text = user?.Role;

        // Доступ по роли
        Guest.Visibility = user == null ? Visibility.Visible : Visibility.Collapsed;
        Account.Visibility = user == null ? Visibility.Collapsed : Visibility.Visible;
        Tools.Visibility = Account.Visibility;
        Orders.Visibility = user?.CanManage == true ? Visibility.Visible : Visibility.Collapsed;
        Search.Clear();
        Category.SelectedIndex = Category.Items.Count == 0 ? -1 : 0;
        Sort.SelectedIndex = 0;
        ApplyFilters();
    }

    private void SelectProduct(object sender, RoutedEventArgs e)
    {
        if (user?.CanOrder != true)
            return;

        var card = (FrameworkElement)sender;
        if (card.DataContext is not Product product)
            return;
        e.Handled = true;
        var dialog = new ProductWindow(user, product.Id, cart) { Owner = this };
        dialog.ShowDialog();
        UpdateBasket();
    }

    private void UpdateBasket()
    {
        Basket.Content = cart.Count == 0 ? "Корзина" : $"Корзина ({cart.Sum(l => l.Quantity)})";
    }

    private void ShowCart(object sender, RoutedEventArgs e)
    {
        if (user?.CanOrder == true)
            OpenOrders(user, cart);
    }

    private void ShowOrders(object sender, RoutedEventArgs e)
    {
        if (user?.CanManage == true)
            OpenOrders(user, null);
    }

    private async void OpenOrders(User account, List<OrderLine>? basket)
    {
        var dialog = new OrdersWindow(account, basket) { Owner = this };
        dialog.ShowDialog();
        UpdateBasket();
        if (dialog.Changed)
            await ReloadAsync();
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
