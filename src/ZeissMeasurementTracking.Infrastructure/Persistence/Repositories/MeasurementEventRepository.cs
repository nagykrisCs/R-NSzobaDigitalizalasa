using Microsoft.EntityFrameworkCore;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.Persistence.Repositories;

internal sealed class MeasurementEventRepository : IMeasurementEventRepository
{
    private readonly MeasurementDbContext _context;

    public MeasurementEventRepository(MeasurementDbContext context) => _context = context;

    public async Task AddAsync(MeasurementEvent measurementEvent, CancellationToken ct = default) =>
        await _context.MeasurementEvents.AddAsync(measurementEvent, ct);

    public Task<bool> ExistsAsync(MeasurementEventType type, string dmcId, string machineId, DateTime eventTime, CancellationToken ct = default) =>
        _context.MeasurementEvents.AnyAsync(e =>
            e.EventType == type && e.DmcId == dmcId && e.MachineId == machineId && e.EventTime == eventTime, ct);

    public Task<MeasurementEvent?> GetLatestFromSourceAsync(string sourceFile, CancellationToken ct = default) =>
        _context.MeasurementEvents
            .Include(e => e.Measurement)
            .Where(e => e.SourceFile == sourceFile)
            .OrderByDescending(e => e.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<MeasurementEvent>> GetRecentAsync(int count, CancellationToken ct = default) =>
        await _context.MeasurementEvents
            .OrderByDescending(e => e.Id)
            .Take(count)
            .ToListAsync(ct);
}
