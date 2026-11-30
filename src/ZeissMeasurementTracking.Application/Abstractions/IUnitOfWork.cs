namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>
/// "Unit of Work": az összes repository függőben lévő változásának mentése EGY atomi lépésben.
/// Így egy esemény és a hozzá tartozó mérés módosítása vagy együtt kerül be, vagy egyik sem.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct = default);
}
