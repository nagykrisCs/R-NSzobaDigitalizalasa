using ZeissMeasurementTracking.Application.Options;

namespace ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;

/// <summary>A dátum-kikövetkeztetés eredménye.</summary>
public sealed record ResolvedEventTime(DateTime EventTime, DateTime ReferenceTime, TimeSpan Deviation, bool IsUncertain);

/// <summary>
/// A TXT-fájl csak időt tartalmaz (HH:mm:ss), dátumot nem. Ez az osztály kiegészíti dátummal.
///
/// Módszer: "legközelebbi előfordulás". A fájlbeli időt a referencianap ELŐTTI napra, magára a
/// referencianapra és az UTÁNA következő napra is ráilleszti, és azt választja, amelyik a
/// legközelebb esik a referenciaidőhöz (alapértelmezés szerint a fájl utolsó módosításához).
///
/// Éjfélátlépés példa: a fájlban 23:59:50 áll, a fájl módosítási ideje 2026.11.12 00:00:03
///   → jelöltek: 11.11 23:59:50 (eltérés 13 mp), 11.12 23:59:50 (~24 óra), 11.13 ... → 11.11 a helyes.
/// Így a mérés kezdete (előző nap) és vége (következő nap) mindig helyes dátumot kap, mert
/// mindkét esemény a saját fájljának időbélyegéből kapja a dátumot.
///
/// Ha a választott időpont is a tűréshatárnál (MaxReferenceDeviation) jobban eltér a referenciától,
/// az esemény IsUncertain jelzést kap – a dátumot ilyenkor NEM tekintjük megerősítettnek.
/// </summary>
public sealed class EventDateResolver
{
    private readonly EventDateResolutionOptions _options;

    public EventDateResolver(EventDateResolutionOptions options) => _options = options;

    public ResolvedEventTime Resolve(TimeOnly time, DateTime fileLastWriteTime, DateTime detectedAt)
    {
        var reference = _options.ReferenceSource == DateReferenceSource.DetectionTime
            ? detectedAt
            : fileLastWriteTime;

        var best = DateTime.MinValue;
        var bestDistance = TimeSpan.MaxValue;
        for (var dayOffset = -1; dayOffset <= 1; dayOffset++)
        {
            var candidate = reference.Date.AddDays(dayOffset).Add(time.ToTimeSpan());
            var distance = (candidate - reference).Duration();
            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        var deviation = best - reference;
        return new ResolvedEventTime(best, reference, deviation, bestDistance > _options.MaxReferenceDeviation);
    }
}
