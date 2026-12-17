namespace ChudoObuv.Models;

internal sealed record User(int Id, string FullName, string Role)
{
    public bool CanEdit => Role == "Администратор";
    public bool CanManage => CanEdit || Role == "Менеджер";
    public bool CanOrder => CanManage || Role == "Авторизованный пользователь";
}
