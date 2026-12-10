namespace RandCheck.Core.Models;

/// <summary>A price seen for an offer at a point in time, kept for price history.</summary>
public sealed record PricePoint(string OfferId, decimal PriceZar, DateTimeOffset CheckedAt);
