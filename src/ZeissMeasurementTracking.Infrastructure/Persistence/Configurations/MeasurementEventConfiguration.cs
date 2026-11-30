using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Infrastructure.Persistence.Configurations;

/// <summary>A nyers START/END eseménynapló táblája.</summary>
internal sealed class MeasurementEventConfiguration : IEntityTypeConfiguration<MeasurementEvent>
{
    public void Configure(EntityTypeBuilder<MeasurementEvent> builder)
    {
        builder.ToTable("MeasurementEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedOnAdd();

        // Enumok szövegként: a táblában (és később Power BI-ban) olvasható "Start"/"End" lesz, nem 1/2.
        builder.Property(e => e.EventType).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(e => e.Outcome).HasConversion<string>().HasMaxLength(40).IsRequired();

        builder.Property(e => e.DmcId).IsRequired().HasMaxLength(Measurement.DmcIdMaxLength);
        builder.Property(e => e.MachineId).IsRequired().HasMaxLength(Measurement.MachineIdMaxLength);
        builder.Property(e => e.RawTime).IsRequired();
        builder.Property(e => e.EventTime).IsRequired();
        builder.Property(e => e.ReferenceTime).IsRequired();
        builder.Property(e => e.SourceFile).IsRequired().HasMaxLength(MeasurementEvent.SourceFileMaxLength);
        builder.Property(e => e.RawLine).IsRequired().HasMaxLength(MeasurementEvent.RawLineMaxLength);
        builder.Property(e => e.Note).HasMaxLength(MeasurementEvent.NoteMaxLength);

        // Duplikáció elleni végső védelem az adatbázis szintjén (újraindítás után is):
        // ugyanaz az esemény (típus + DMC + gép + időpont) csak egyszer szerepelhet.
        builder.HasIndex(e => new { e.EventType, e.DmcId, e.MachineId, e.EventTime }).IsUnique();
        builder.HasIndex(e => e.SourceFile);

        builder.HasOne(e => e.Measurement)
            .WithMany()
            .HasForeignKey(e => e.MeasurementId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Ignore(e => e.IsTransient);
        builder.Ignore(e => e.TargetTimestamp);
    }
}
