using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;

namespace DrinkTrack.Tests;

/// <summary>Datos de partida de los tests.</summary>
internal static class Make
{
    public static readonly Guid Ana = Id(1), Luis = Id(2), Eva = Id(3), Bar = Id(101), Pub = Id(102), Pena = Id(103);
    public static readonly NightCalendar Calendar = new();
    /// <summary>Sábado 12 de diciembre de 2026, 23:00 en Madrid.</summary>
    public static readonly DateTime Now = new(2026, 12, 12, 22, 0, 0, DateTimeKind.Utc);

    public static Guid Id(int n) => new($"00000000-0000-4000-8000-{n:000000000000}");
    public static LogicalNightDate Night(int year, int month, int day) => new(new(year, month, day));
    public static DateTime Utc(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    public static Drink Beer() => new(Ana, "Cerveza", DrinkCategory.Beer, [new("Tercio", new(330), new(5)), new("Caña", new(200), new(5))], false);

    public static Consumption Consumption(Guid? who = null, int quantity = 1, DateTime? at = null, Guid? venue = null, Drink? drink = null)
    {
        drink ??= Beer();
        return new(who ?? Ana, drink, drink.Formats[0].Id, quantity, null, new(at ?? Now, venue), Calendar, Now);
    }

    private static int _next = 1000;
    public static ConsumptionFact Fact(Guid? who = null, DateTime? at = null, Guid? venue = null, int points = 3, int quantity = 1, string drink = "Cerveza", DrinkCategory category = DrinkCategory.Beer, Guid? party = null, decimal spent = 0, Guid? format = null) =>
        new(Id(_next++), who ?? Ana, Id(500 + drink.Length), format ?? Id(600 + drink.Length), drink, category, quantity, points, 330 * quantity, 1.3m * quantity, spent, at ?? Now, Calendar.NightOf(at ?? Now), venue, party, null);
}
