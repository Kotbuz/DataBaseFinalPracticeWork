using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ChudoObuv.Models;
using ChudoObuv.Repositories;

namespace ChudoObuv.Views;

public partial class OrdersWindow : Window
{
    private readonly User user;
    private readonly OrderRepository repository;
    private readonly List<OrderLine>? cart;
    public bool Changed { get; private set; }

    internal OrdersWindow(User user, List<OrderLine>? cart)
    {
        if (!user.CanOrder || (cart == null && !user.CanManage))
            throw new UnauthorizedAccessException();

        InitializeComponent();
        this.user = user;
        this.cart = cart;
        repository = new OrderRepository(user);

        // Корзина или список заказов
        bool isCart = cart != null;
        OrderList.Visibility = isCart ? Visibility.Collapsed : Visibility.Visible;
        OrderActions.Visibility = OrderList.Visibility;
        Editing.Visibility = user.CanEdit ? Visibility.Visible : Visibility.Collapsed;
        CartActions.Visibility = isCart ? Visibility.Visible : Visibility.Collapsed;
        Buyer.Visibility = isCart && user.CanManage ? Visibility.Visible : Visibility.Collapsed;
        if (isCart)
        {
            Heading.Text = "Корзина";
            Title = "Чудо Обувь — Корзина";
        }
    }

    private async void LoadData(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (cart == null)
            {
                await ReloadOrders();
                return;
            }
            ShowLines(cart);
            if (user.CanManage)
            {
                Customer.ItemsSource = await repository.CustomersAsync();
                Customer.SelectedValue = user.Id;
            }
        });
    }

    private async Task RunAsync(Func<Task> action, bool placingOrder = false)
    {
        if (!Panel.IsEnabled)
            return;
        // Защита от двойного нажатия
        Panel.IsEnabled = false;
        Message.Text = "";
        try
        {
            await action();
        }
        catch (Exception error)
        {
            Message.Text = Data.Database.ErrorMessage(error, placingOrder);
        }
        finally
        {
            Panel.IsEnabled = true;
        }
    }

    private void CheckClosing(object sender, CancelEventArgs e)
    {
        e.Cancel = !Panel.IsEnabled;
    }

    private async Task ReloadOrders(int? selectedId = null)
    {
        var orders = await repository.OrdersAsync();
        OrderList.ItemsSource = orders;
        OrderList.SelectedItem = orders.Find(o => o.Id == selectedId) ?? orders.FirstOrDefault();
        if (orders.Count == 0)
            Message.Text = "Заказов пока нет.";
        await LoadLines();
    }

    private async void SelectOrder(object sender, SelectionChangedEventArgs e)
    {
        if (Panel.IsEnabled)
            await RunAsync(LoadLines);
    }

    private async Task LoadLines()
    {
        Lines.ItemsSource = null;
        Total.Text = "";
        OrderDate.SelectedDate = null;
        if (OrderList.SelectedItem is not Order order)
            return;
        OrderDate.SelectedDate = order.Date;
        ShowLines(await repository.LinesAsync(order.Id));
    }

    private void ShowLines(List<OrderLine> items)
    {
        Lines.ItemsSource = null;
        Lines.ItemsSource = items;
        Lines.SelectedIndex = items.Count > 0 ? 0 : -1;
        Total.Text = $"Итого: {items.Sum(l => l.Amount):N2} ₽";
        Confirm.IsEnabled = items.Count > 0;
        Message.Text = cart?.Count == 0 ? "Корзина пуста. Выберите модель и размер в каталоге." : "";
    }

    private void SelectLine(object sender, SelectionChangedEventArgs e)
    {
        Quantity.Text = (Lines.SelectedItem as OrderLine)?.Quantity.ToString() ?? "";
        if (cart != null)
            CheckQuantity();
    }

    private void QuantityChanged(object sender, TextChangedEventArgs e)
    {
        if (cart != null)
            CheckQuantity();
    }

    private bool CheckQuantity()
    {
        if (cart == null || cart.Count == 0)
            return false;

        // Изменения ещё не применены
        Confirm.IsEnabled = false;
        if (Lines.SelectedItem is not OrderLine item)
            return false;

        if (!TryReadQuantity(out int count))
            return false;

        if (count != item.Quantity)
        {
            Message.Text = "Нажмите «Изменить количество», чтобы пересчитать сумму заказа.";
            return false;
        }

        Message.Text = "";
        Confirm.IsEnabled = true;
        return true;
    }

    private bool TryReadQuantity(out int count)
    {
        if (int.TryParse(Quantity.Text, out count) && count > 0)
            return true;

        Message.Text = "Введите целое число пар больше нуля.";
        return false;
    }

    private void RemoveFromCart(object sender, RoutedEventArgs e)
    {
        if (cart == null || Lines.SelectedItem is not OrderLine item)
            return;
        cart.Remove(item);
        ShowLines(cart);
    }

    private async void UpdateQuantity(object sender, RoutedEventArgs e)
    {
        if (cart == null || Lines.SelectedItem is not OrderLine item)
            return;
        if (!TryReadQuantity(out int count))
            return;

        await RunAsync(async () =>
        {
            int available = await repository.AvailableAsync(item.StockId);
            if (count > available)
            {
                Message.Text = $"Доступно пар: {available}. Уменьшите количество или уберите позицию.";
                return;
            }
            cart[cart.IndexOf(item)] = item with { Quantity = count };
            ShowLines(cart);
        });
    }

    private async void Checkout(object sender, RoutedEventArgs e)
    {
        if (cart == null || !CheckQuantity())
            return;
        // Сотрудник выбирает клиента
        int customerId = user.Id;
        if (user.CanManage)
        {
            if (Customer.SelectedValue is not int id)
            {
                Message.Text = "Выберите клиента.";
                return;
            }
            customerId = id;
        }
        if (!Ask("Оформить заказ?", "Подтверждение заказа"))
            return;
        await RunAsync(async () =>
        {
            int number = await repository.CreateAsync(cart, customerId);
            Changed = true;
            cart.Clear();
            MessageBox.Show(this, $"Заказ № {number} оформлен.", "Заказ сохранён",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }, placingOrder: true);
        if (Changed)
            Close();
    }

    private bool Ask(string text, string title) =>
        MessageBox.Show(this, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void DeleteOrder(object sender, RoutedEventArgs e)
    {
        if (!user.CanManage || OrderList.SelectedItem is not Order order)
            return;
        if (!Ask($"Удалить заказ № {order.Id} и вернуть все пары на склад?", "Удаление заказа"))
            return;
        await RunAsync(async () =>
        {
            await repository.DeleteAsync(order.Id);
            Changed = true;
            await ReloadOrders();
        });
    }

    private async void DeleteLine(object sender, RoutedEventArgs e)
    {
        if (!user.CanEdit || OrderList.SelectedItem is not Order order || Lines.SelectedItem is not OrderLine line)
            return;
        if (!Ask($"Убрать «{line.Product}» из заказа № {order.Id}?", "Удаление позиции"))
            return;
        await RunAsync(async () =>
        {
            await repository.DeleteAsync(order.Id, line.StockId);
            Changed = true;
            await ReloadOrders(order.Id);
        });
    }

    private async void SaveDate(object sender, RoutedEventArgs e)
    {
        if (!user.CanEdit || OrderList.SelectedItem is not Order order)
            return;
        if (OrderDate.SelectedDate is not DateTime date)
        {
            Message.Text = "Выберите дату заказа.";
            return;
        }
        await RunAsync(async () =>
        {
            await repository.ChangeDateAsync(order.Id, date);
            Changed = true;
            await ReloadOrders(order.Id);
        });
    }
}
