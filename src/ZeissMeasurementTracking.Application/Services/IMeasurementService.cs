using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.Services;

/// <summary>
/// Az alkalmazás használati esetei (use case-ek). A konzol – és később a webes
/// mérőszobatérkép – kizárólag ezen az interfészen keresztül éri el a funkciókat.
/// </summary>
public interface IMeasurementService
{
    Task<MeasurementDto> CreateAsync(CreateMeasurementRequest request, CancellationToken ct = default);
    Task<MeasurementDto> RecordTimestampAsync(int id, TimestampType type, DateTime value, CancellationToken ct = default);
    Task<MeasurementDto> ClearTimestampAsync(int id, TimestampType type, CancellationToken ct = default);
    Task<MeasurementDto?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<MeasurementDto>> GetByDmcIdAsync(string dmcId, CancellationToken ct = default);
    Task<IReadOnlyList<MeasurementDto>> GetAllAsync(CancellationToken ct = default);
    Task<LeadTimeSummary> GetLeadTimeSummaryAsync(CancellationToken ct = default);
    Task<ImportSummary> ImportFromFileAsync(string filePath, CancellationToken ct = default);
}
