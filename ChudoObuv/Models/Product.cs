namespace ChudoObuv.Models;

public sealed record Product(
    int Id,
    string Name,
    string Category,
    string Manufacturer,
    string Composition,
    string? ImageFile,
    decimal FinalPrice,
    long TotalAvailable,
    string Availability,
    bool LowStock,
    string Description);
