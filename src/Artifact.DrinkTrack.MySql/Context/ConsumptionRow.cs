using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;

namespace Artifact.DrinkTrack.MySql.Context;

/// <summary>La misma tabla que <see cref="Consumption"/>, solo para leer y con tipos que se pueden sumar y comparar en SQL.</summary>
public class ConsumptionRow
{
    public Guid Id { get; init; }
    public Guid ParticipantId { get; init; }
    public Guid DrinkId { get; init; }
    public Guid FormatId { get; init; }
    public string DrinkName { get; init; } = "";
    public DrinkCategory Category { get; init; }
    public int Quantity { get; init; }
    public int Points { get; init; }
    public int VolumeMl { get; init; }
    public decimal StandardUnits { get; init; }
    public decimal? UnitPrice { get; init; }
    public DateTime ConsumedAt { get; init; }
    public DateTime RecordedAt { get; init; }
    public DateOnly Night { get; init; }
    public Guid? VenueId { get; init; }
    public Guid? EventId { get; init; }
    public Guid? RoundId { get; init; }

    public ConsumptionFact ToFact() =>
        new(
            Id,
            ParticipantId,
            DrinkId,
            FormatId,
            DrinkName,
            Category,
            Quantity,
            Points,
            VolumeMl * Quantity,
            StandardUnits,
            (UnitPrice ?? 0) * Quantity,
            ConsumedAt,
            new LogicalNightDate(Night),
            VenueId,
            EventId,
            RoundId
        );
}
