using System.Linq.Expressions;
using System.Text.Json;
using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Rounds;
using DrinkTrack.Domain.Venues;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Artifact.DrinkTrack.MySql.Context;

/// <summary>El esquema lo crean los scripts de Migrations/Scripts, no las migraciones de EF.</summary>
public class DrinkTrackDbContext(DbContextOptions<DrinkTrackDbContext> options) : DbContext(options)
{
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<AccessSession> AccessSessions => Set<AccessSession>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<Drink> Drinks => Set<Drink>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<Mayoralty> Mayoralties => Set<Mayoralty>();
    public DbSet<DrinkingEvent> Events => Set<DrinkingEvent>();
    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Consumption> Consumptions => Set<Consumption>();
    public DbSet<DiscardedPhoto> DiscardedPhotos => Set<DiscardedPhoto>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<ParticipantAchievement> Unlocked => Set<ParticipantAchievement>();
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<RankingLeadership> Leaderships => Set<RankingLeadership>();
    public IQueryable<ConsumptionRow> Rows => Set<ConsumptionRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();
        builder.Properties<Enum>().HaveConversion<string>();
        builder.Properties<CoreUserId>().HaveConversion<CoreUserIdConverter>();
        builder.Properties<Points>().HaveConversion<PointsConverter>();
        builder.Properties<VolumeMl>().HaveConversion<VolumeConverter>();
        builder.Properties<AlcoholPercentage>().HaveConversion<AlcoholConverter>().HaveColumnType("decimal(4,1)");
        builder.Properties<Money>().HaveConversion<MoneyConverter>().HaveColumnType("decimal(8,2)");
        builder.Properties<LogicalNightDate>().HaveConversion<NightConverter>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Participant>(e =>
        {
            Root(e, "participants");
            Column(e, x => x.UserId, "core_user_id");
            Column(e, x => x.Alias, "alias");
            Column(e, x => x.DefaultGroupId, "default_group_id");
            Column(e, x => x.CreatedAt, "created_at");
            e.ComplexProperty(
                x => x.Limits,
                l =>
                {
                    l.Property(x => x.Units).HasColumnName("units_limit").HasColumnType("decimal(4,1)");
                    l.Property(x => x.Budget).HasColumnName("budget").HasColumnType("decimal(8,2)");
                    l.Property(x => x.Period).HasColumnName("limit_period");
                }
            );
            e.ComplexProperty(
                x => x.DailyStreak,
                s =>
                {
                    s.Property(x => x.Current).HasColumnName("daily_streak");
                    s.Property(x => x.Best).HasColumnName("best_daily_streak");
                }
            );
            e.ComplexProperty(
                x => x.WeekendStreak,
                s =>
                {
                    s.Property(x => x.Current).HasColumnName("weekend_streak");
                    s.Property(x => x.Best).HasColumnName("best_weekend_streak");
                }
            );
        });
        model.Entity<AccessSession>(e =>
        {
            e.ToTable("access_sessions").HasKey(x => x.Hash);
            Column(e, x => x.Hash, "hash");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.IsAdmin, "is_admin");
            Column(e, x => x.SsoSession, "sso_session");
            Column(e, x => x.ExpiresAt, "expires_at");
        });
        model.Entity<Group>(e =>
        {
            Root(e, "drinking_groups");
            Column(e, x => x.Name, "name");
            Column(e, x => x.Description, "description");
            Column(e, x => x.InviteCode, "invite_code");
            Column(e, x => x.CreatedAt, "created_at");
            Children(e, x => x.Members, "_members", "group_id");
        });
        model.Entity<GroupMember>(e =>
        {
            Child(e, x => x.Id, "group_members");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.Role, "role");
            Column(e, x => x.JoinedAt, "joined_at");
        });
        model.Entity<Drink>(e =>
        {
            Root(e, "drinks");
            Column(e, x => x.Name, "name");
            Column(e, x => x.NormalizedName, "normalized_name");
            Column(e, x => x.Category, "category");
            Column(e, x => x.CreatedBy, "created_by");
            Column(e, x => x.Position, "position");
            Column(e, x => x.ArchivedAt, "archived_at");
            Children(e, x => x.Formats, "_formats", "drink_id");
        });
        model.Entity<DrinkFormat>(e =>
        {
            Child(e, x => x.Id, "drink_formats");
            Column(e, x => x.Name, "name");
            Column(e, x => x.Volume, "volume_ml");
            Column(e, x => x.Alcohol, "alcohol_percentage");
            Column(e, x => x.Points, "points");
            Column(e, x => x.GuidePrice, "guide_price");
            Column(e, x => x.Position, "position");
            Column(e, x => x.ArchivedAt, "archived_at");
        });
        model.Entity<Venue>(e =>
        {
            Root(e, "venues");
            Column(e, x => x.Name, "name");
            Column(e, x => x.Key, "dedupe_key");
            Column(e, x => x.Type, "type");
            Column(e, x => x.Locality, "locality");
            Column(e, x => x.CreatedBy, "created_by");
            Column(e, x => x.ArchivedAt, "archived_at");
            e.OwnsOne(
                x => x.Coordinates,
                g =>
                {
                    g.Property(x => x.Latitude).HasColumnName("latitude").HasColumnType("decimal(8,5)");
                    g.Property(x => x.Longitude).HasColumnName("longitude").HasColumnType("decimal(8,5)");
                }
            );
        });
        model.Entity<Mayoralty>(e =>
        {
            Root(e, "venue_mayors");
            Column(e, x => x.VenueId, "venue_id");
            Column(e, x => x.HolderId, "participant_id");
            Column(e, x => x.Points, "points");
            Column(e, x => x.Since, "since");
            Column(e, x => x.Until, "until");
        });
        model.Entity<DrinkingEvent>(e =>
        {
            Root(e, "drinking_events");
            Column(e, x => x.Name, "name");
            Column(e, x => x.GroupId, "group_id");
            Column(e, x => x.CreatedBy, "created_by");
            Column(e, x => x.StartsAt, "starts_at");
            Column(e, x => x.EndsAt, "ends_at");
            Column(e, x => x.ClosedAt, "closed_at");
            Column(e, x => x.Summary, "summary")
                .HasColumnType("json")
                .HasConversion(
                    s => JsonSerializer.Serialize(s, JsonSerializerOptions.Default),
                    t => JsonSerializer.Deserialize<EventSummary>(t, JsonSerializerOptions.Default)
                );
            Children(e, x => x.Participants, "_participants", "event_id");
        });
        model.Entity<EventParticipant>(e =>
        {
            Child(e, x => x.Id, "event_participants");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.JoinedAt, "joined_at");
        });
        model.Entity<Round>(e =>
        {
            Root(e, "rounds");
            Column(e, x => x.InvitedBy, "invited_by");
            Column(e, x => x.FormatId, "format_id");
            Column(e, x => x.GroupId, "group_id");
            Column(e, x => x.VenueId, "venue_id");
            Column(e, x => x.EventId, "event_id");
            Column(e, x => x.TotalCost, "total_cost");
            Column(e, x => x.Night, "night");
            Column(e, x => x.RecordedAt, "recorded_at");
            Children(e, x => x.Recipients, "_recipients", "round_id");
        });
        model.Entity<RoundRecipient>(e =>
        {
            Child(e, x => x.Id, "round_recipients");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.ConsumptionId, "consumption_id");
            e.HasOne<Consumption>().WithMany().HasForeignKey(x => x.ConsumptionId).OnDelete(DeleteBehavior.Cascade); // Para guardar en orden.
        });
        model.Entity<Consumption>(e =>
        {
            Root(e, "consumptions");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.DrinkId, "drink_id");
            Column(e, x => x.FormatId, "format_id");
            Column(e, x => x.DrinkName, "drink_name");
            Column(e, x => x.FormatName, "format_name");
            Column(e, x => x.Category, "category");
            Column(e, x => x.UnitPoints, "unit_points");
            Column(e, x => x.Volume, "volume_ml");
            Column(e, x => x.Alcohol, "alcohol_percentage");
            Column(e, x => x.Quantity, "quantity");
            Column(e, x => x.PointsAwarded, "points");
            Column(e, x => x.AlcoholGrams, "alcohol_grams").HasColumnType("decimal(9,2)");
            Column(e, x => x.StandardUnits, "standard_units").HasColumnType("decimal(8,2)");
            Column(e, x => x.UnitPrice, "unit_price");
            Column(e, x => x.ConsumedAt, "consumed_at");
            Column(e, x => x.RecordedAt, "recorded_at");
            Column(e, x => x.Night, "night");
            Column(e, x => x.VenueId, "venue_id");
            Column(e, x => x.EventId, "event_id");
            Column(e, x => x.RoundId, "round_id");
            e.HasOne<Round>().WithMany().HasForeignKey(x => x.RoundId).OnDelete(DeleteBehavior.SetNull);
            Children(e, x => x.Reactions, "_reactions", "consumption_id");
            e.Ignore(x => x.PhotoId);
            e.OwnsOne(
                x => x.Photo,
                p =>
                {
                    p.ToTable("consumption_photos").WithOwner().HasForeignKey("consumption_id");
                    p.Property(x => x.PhotoId).HasColumnName("photo_id");
                }
            );
        });
        model.Entity<DiscardedPhoto>(e =>
        {
            e.ToTable("discarded_photos").HasKey(x => x.PhotoId);
            e.Property(x => x.PhotoId).HasColumnName("photo_id").ValueGeneratedNever();
            Column(e, x => x.DueAt, "due_at");
        });
        model.Entity<Reaction>(e =>
        {
            Child(e, x => x.Id, "reactions");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.Type, "type");
        });
        model.Entity<ConsumptionRow>(e =>
        {
            e.HasNoKey().ToView("consumptions");
            Column(e, x => x.Id, "id");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.DrinkId, "drink_id");
            Column(e, x => x.FormatId, "format_id");
            Column(e, x => x.DrinkName, "drink_name");
            Column(e, x => x.Category, "category");
            Column(e, x => x.Quantity, "quantity");
            Column(e, x => x.Points, "points");
            Column(e, x => x.VolumeMl, "volume_ml");
            Column(e, x => x.StandardUnits, "standard_units").HasColumnType("decimal(8,2)");
            Column(e, x => x.UnitPrice, "unit_price").HasColumnType("decimal(8,2)");
            Column(e, x => x.ConsumedAt, "consumed_at");
            Column(e, x => x.RecordedAt, "recorded_at");
            Column(e, x => x.Night, "night");
            Column(e, x => x.VenueId, "venue_id");
            Column(e, x => x.EventId, "event_id");
            Column(e, x => x.RoundId, "round_id");
        });
        model.Entity<Achievement>(e =>
        {
            e.ToTable("achievements").HasKey(x => x.Code);
            Column(e, x => x.Code, "code");
            Column(e, x => x.Name, "name");
            Column(e, x => x.Description, "description");
            Column(e, x => x.Repeatable, "repeatable");
            Column(e, x => x.Position, "position");
        });
        model.Entity<ParticipantAchievement>(e =>
        {
            Root(e, "participant_achievements");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.Code, "code");
            Column(e, x => x.Context, "context");
            Column(e, x => x.ConsumptionId, "consumption_id");
            Column(e, x => x.EventId, "event_id");
            Column(e, x => x.UnlockedAt, "unlocked_at");
            e.Ignore(x => x.Key);
        });
        model.Entity<Notice>(e =>
        {
            Child(e, x => x.Id, "notices");
            Column(e, x => x.Kind, "kind");
            Column(e, x => x.ParticipantId, "participant_id");
            Column(e, x => x.PreviousId, "previous_id");
            Column(e, x => x.VenueId, "venue_id");
            Column(e, x => x.GroupId, "group_id");
            Column(e, x => x.EventId, "event_id");
            Column(e, x => x.AchievementCode, "achievement_code");
            Column(e, x => x.Count, "count");
            Column(e, x => x.At, "at");
        });
        model.Entity<RankingLeadership>(e =>
        {
            Root(e, "ranking_leaders");
            Column(e, x => x.GroupId, "group_id");
            Column(e, x => x.Month, "month");
            Column(e, x => x.LeaderId, "participant_id");
        });
    }

    private static PropertyBuilder<TProperty> Column<T, TProperty>(
        EntityTypeBuilder<T> e,
        Expression<Func<T, TProperty>> property,
        string name
    )
        where T : class => e.Property(property).HasColumnName(name);

    private static void Root<T>(EntityTypeBuilder<T> e, string table)
        where T : AggregateRoot => Child(e, x => x.Id, table);

    private static void Child<T>(EntityTypeBuilder<T> e, Expression<Func<T, Guid>> id, string table)
        where T : class
    {
        e.ToTable(table);
        // El dominio asigna el identificador: así EF distingue una entidad nueva de una ya guardada.
        e.Property(id).HasColumnName("id").ValueGeneratedNever();
    }

    /// <summary>Entidades internas de un agregado: se cargan siempre con él y desaparecen con él.</summary>
    private static void Children<T, TChild>(
        EntityTypeBuilder<T> e,
        Expression<Func<T, IEnumerable<TChild>?>> navigation,
        string field,
        string foreignKey
    )
        where T : class
        where TChild : class
    {
        e.HasMany(navigation).WithOne().HasForeignKey(foreignKey).IsRequired().OnDelete(DeleteBehavior.Cascade);
        var name = ((MemberExpression)navigation.Body).Member.Name;
        e.Navigation(name).HasField(field).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class CoreUserIdConverter() : ValueConverter<CoreUserId, Guid>(v => v.Value, v => new CoreUserId(v));

    private sealed class PointsConverter() : ValueConverter<Points, int>(v => v.Value, v => new Points(v));

    private sealed class VolumeConverter() : ValueConverter<VolumeMl, int>(v => v.Value, v => new VolumeMl(v));

    private sealed class AlcoholConverter() : ValueConverter<AlcoholPercentage, decimal>(v => v.Value, v => new AlcoholPercentage(v));

    private sealed class MoneyConverter() : ValueConverter<Money, decimal>(v => v.Amount, v => new Money(v));

    private sealed class NightConverter() : ValueConverter<LogicalNightDate, DateOnly>(v => v.Value, v => new LogicalNightDate(v));
}
