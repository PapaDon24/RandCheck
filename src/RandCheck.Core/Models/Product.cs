namespace RandCheck.Core.Models;

/// <summary>A thing a shopper can buy, independent of any store (for example "Clover Full Cream Milk 2 L").</summary>
public sealed record Product(
    string Id,
    string Name,
    string? Brand,
    string Category,
    PackSize? Size,
    string? Barcode);
