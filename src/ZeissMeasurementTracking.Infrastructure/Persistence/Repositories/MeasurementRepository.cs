using Microsoft.EntityFrameworkCore;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Az IMeasurementRepository EF Core-os megvalósítása.
/// OOP – POLIMORFIZMUS: a szolgáltatás az interfészt hívja; futásidőben ez az osztály
/// válaszol. Tesztben vagy SQL Server alatt ugyanez a hívás más megvalósításra futhat.
/// </summary>
internal sealed class MeasurementRepository : IMeasurementRepository
{
    private readonly MeasurementDbContext _context;

    public MeasurementRepository(MeasurementDbContext context) => _context = context;

    public async Task AddAsync(Measurement measurement, CancellationToken ct = default) =>
        await _context.Measurements.AddAsync(measurement, ct);

    public async Task AddRangeAsync(IEnumerable<Measurement> measurements, CancellationToken ct = default) =>
        await _context.Measurements.AddRangeAsync(measurements, ct);

    public Task<Measurement?> GetByIdAsync(int id, CancellationToken ct = default) =>
        _context.Measurements.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<Measurement>> GetByDmcIdAsync(string dmcId, CancellationToken ct = default) =>
        await _context.Measurements
            .Where(m => m.DmcId == dmcId)
            .OrderBy(m => m.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetAllAsync(CancellationToken ct = default) =>
        await _context.Measurements
            .OrderBy(m => m.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetForMatchingAsync(
        string dmcId, string machineId, DateTime from, DateTime to, CancellationToken ct = default) =>
        await _context.Measurements
            .Where(m => m.DmcId == dmcId && m.MachineId == machineId
                        && ((m.StartedAt >= from && m.StartedAt <= to)
                            || (m.FinishedAt >= from && m.FinishedAt <= to)))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetCompletedSinceAsync(DateTime since, CancellationToken ct = default) =>
        await _context.Measurements
            .Where(m => m.StartedAt != null && m.FinishedAt != null && m.FinishedAt >= since)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetActiveOrRecentAsync(DateTime since, CancellationToken ct = default) =>
        await _context.Measurements
            .Where(m => m.StartedAt >= since || m.FinishedAt >= since)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetUnflaggedOpenOnMachineAsync(
        string machineId, DateTime startedBefore, CancellationToken ct = default) =>
        await _context.Measurements
            .Where(m => m.MachineId == machineId
                        && m.StartedAt != null && m.StartedAt < startedBefore
                        && m.FinishedAt == null
                        && (m.Issues & MeasurementIssues.EndMissing) != MeasurementIssues.EndMissing)
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);
}
