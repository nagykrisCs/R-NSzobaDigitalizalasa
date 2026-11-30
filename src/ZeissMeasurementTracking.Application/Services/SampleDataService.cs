using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.Services;

/// <summary>
/// KIZÁRÓLAG FIKTÍV tesztadatok betöltése. Az adatok a valós helyzeteket modellezik:
/// teljes mérés, OK-gomb késés, hiányzó T4 (a CALYPSO jelenlegi állapota), folyamatban lévő
/// mérés, ismételt mérés ugyanazon a DMC-n. Az entitásokat a domain konstruktorán és
/// metódusain keresztül hozzuk létre, így a tesztadatok is átesnek a validáción.
/// </summary>
public sealed class SampleDataService
{
    private readonly IMeasurementRepository _repository;

    public SampleDataService(IMeasurementRepository repository) => _repository = repository;

    public async Task<int> LoadSampleDataAsync(CancellationToken ct = default)
    {
        var day = new DateTime(2026, 11, 11);
        var samples = new List<Measurement>
        {
            // 1) Ideális, teljes mérés: rövid OK-késés.
            Create("FAKE-DMC-0001", "192161", 2, day,
                "06:10:00", "06:40:00", "07:05:12", "07:20:12", "07:21:00"),

            // 2) A projekt alapproblémája: a mérés 10:48:41-kor kész, az OK csak 11:03:41-kor (15 perc).
            Create("FAKE-DMC-0002", "192161", 1, day,
                "09:50:00", "10:20:00", "10:33:41", "10:48:41", "11:03:41"),

            // 3) Ugyanaz az alkatrész újramérése (ismételt mérés) – ezért nem lehet a DMC kulcs.
            Create("FAKE-DMC-0002", "192162", 1, day,
                "11:05:00", "11:06:00", "11:20:00", "11:36:30", "11:38:00"),

            // 4) Jelenlegi CALYPSO-helyzet: a tényleges mérésvég (T4) ismeretlen, csak az OK (T5).
            Create("FAKE-DMC-0003", "192163", 3, day,
                "08:00:00", "08:45:00", "09:10:00", null, "09:55:00"),

            // 5) Folyamatban lévő mérés (T4, T5 még nincs).
            Create("FAKE-DMC-0004", "192162", 2, day,
                "12:00:00", "12:30:00", "13:15:00", null, null),

            // 6) Hosszú várakozás a mérőszobában (veszteségidő az előkészítésben).
            Create("FAKE-DMC-0005", "192163", 3, day,
                "07:00:00", "07:30:00", "10:45:00", "11:05:00", "11:07:30"),

            // 7) Még csak regisztrálva, nem érkezett meg.
            Create("FAKE-DMC-0006", "192161", 3, day,
                "13:40:00", null, null, null, null),

            // 8) Teljes mérés másik napon, másik gépen.
            Create("FAKE-DMC-0007", "192164", 1, day.AddDays(1),
                "06:05:00", "06:15:00", "06:20:00", "06:52:30", "07:10:00"),
        };

        await _repository.AddRangeAsync(samples, ct);
        await _repository.SaveChangesAsync(ct);
        return samples.Count;
    }

    /// <summary>Segédmetódus: "HH:mm:ss" időpontokból mérést épít; a null időpont hiányzó időbélyeg.</summary>
    private static Measurement Create(string dmc, string machine, int priority, DateTime day,
        string? t1, string? t2, string? t3, string? t4, string? t5)
    {
        var m = new Measurement(dmc, machine, priority);
        string?[] times = [t1, t2, t3, t4, t5];
        var types = Enum.GetValues<TimestampType>();

        for (var i = 0; i < times.Length; i++)
        {
            if (times[i] is { } time)
                m.RecordTimestamp(types[i], day + TimeSpan.Parse(time));
        }
        return m;
    }
}
