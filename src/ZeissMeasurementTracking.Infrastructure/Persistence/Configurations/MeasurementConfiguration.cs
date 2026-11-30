using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Infrastructure.Persistence.Configurations;

/// <summary>
/// A Measurement entitás táblaleképezése. Szándékosan itt van és nem attribútumokként az
/// entitáson: így a Domain réteg semmit nem tud az adatbázisról (tiszta onion mag).
/// </summary>
internal sealed class MeasurementConfiguration : IEntityTypeConfiguration<Measurement>
{
    public void Configure(EntityTypeBuilder<Measurement> builder)
    {
        builder.ToTable("Measurements", table =>
            table.HasCheckConstraint("CK_Measurements_Priority",
                $"Priority BETWEEN {Measurement.MinPriority} AND {Measurement.MaxPriority}"));

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedOnAdd();

        builder.Property(m => m.DmcId).IsRequired().HasMaxLength(Measurement.DmcIdMaxLength);
        builder.Property(m => m.MachineId).IsRequired().HasMaxLength(Measurement.MachineIdMaxLength);
        builder.Property(m => m.Priority);   // nullable: a CALYPSO-eseményekből létrejövő méréseknek nincs prioritása

        // Az öt időbélyeg: nullable oszlopok (a hiányzó érték NULL).
        builder.Property(m => m.RegisteredAt);
        builder.Property(m => m.ArrivedAt);
        builder.Property(m => m.StartedAt);
        builder.Property(m => m.FinishedAt);
        builder.Property(m => m.ConfirmedAt);

        // [Flags] enum egész számként (pl. 5 = StartMissing | DateUncertain).
        builder.Property(m => m.Issues).IsRequired().HasDefaultValue(Domain.Enums.MeasurementIssues.None);

        // A DMC nem egyedi (ismételt mérés!), de gyakran keresünk rá – ezért sima index.
        builder.HasIndex(m => m.DmcId);
        builder.HasIndex(m => m.MachineId);

        // Számított tulajdonságok – nem kerülnek az adatbázisba.
        builder.Ignore(m => m.Status);
        builder.Ignore(m => m.IsComplete);
        builder.Ignore(m => m.IsTransient);
        builder.Ignore(m => m.IsOpen);
        builder.Ignore(m => m.ActualCycleTime);

        // Párosításhoz: gyors keresés DMC + gép + időpont szerint.
        builder.HasIndex(m => new { m.DmcId, m.MachineId, m.StartedAt });
    }
}
