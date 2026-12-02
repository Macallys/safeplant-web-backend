using PlantMonitoring.Domain.Interfaces;
using PlantMonitoring.Domain.Services;
using Microsoft.EntityFrameworkCore;
using SafetyActuation.Domain.Entities;
using SafetyActuation.Domain.Services;
using SharedKernel.Domain;

namespace SafetyActuation.Infrastructure.Persistence;

public sealed class EfAreaSafetyStatus : IAreaSafetyStatus
{
    private readonly SafetyActuationDbContext _db;
    private readonly IAreaStore _areas;
    private readonly IReadingStore _readings;
    private readonly IThresholdStore _thresholds;
    private readonly IClock _clock;

    public EfAreaSafetyStatus(SafetyActuationDbContext db, IAreaStore areas,
        IReadingStore readings, IThresholdStore thresholds, IClock clock)
    {
        _db = db;
        _areas = areas;
        _readings = readings;
        _thresholds = thresholds;
        _clock = clock;
    }

    public async Task RefreshAsync(Guid areaId, CancellationToken cancellationToken)
    {
        // Serialize reconcilers across requests without replacing actuator state.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM public.industrial_areas WHERE id = {areaId} FOR UPDATE", cancellationToken);
        if (await _areas.FindByIdAsync(areaId, cancellationToken) is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var thresholds = await _thresholds.FindByAreaIdAsync(areaId, cancellationToken);
        var co2 = await _readings.LatestCarbonDioxideAsync(areaId, cancellationToken);
        var noise = await _readings.LatestNoiseAsync(areaId, cancellationToken);
        var severity = ExposurePolicy.Severity(co2?.Ppm, thresholds?.Co2LimitPpm,
            noise?.Db, thresholds?.NoiseLimitDb);
        var exposure = await _db.Exposures.SingleOrDefaultAsync(item => item.AreaId == areaId, cancellationToken);
        if (exposure is null)
        {
            _db.Exposures.Add(ExposureState.Record(areaId, severity, ExposurePolicy.Highlighted(severity)));
        }
        else
        {
            exposure.Apply(severity, ExposurePolicy.Highlighted(severity));
        }

        var open = await _db.Alerts.Where(alert => alert.AreaId == areaId && alert.WithdrawnAt == null)
            .OrderBy(alert => alert.RaisedAt).ToListAsync(cancellationToken);
        if (severity != ExposurePolicy.None && open.Count == 0)
        {
            _db.Alerts.Add(EnvironmentalAlert.Raise(Guid.NewGuid(), areaId, _clock.UtcNow));
        }
        foreach (var alert in open.Skip(severity == ExposurePolicy.None ? 0 : 1))
        {
            alert.Withdraw(_clock.UtcNow);
        }
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public AreaSafetySnapshot ForArea(Guid areaId)
    {
        var exposure = _db.Exposures.SingleOrDefault(entry => entry.AreaId == areaId);
        var alertActive = _db.Alerts.Any(alert => alert.AreaId == areaId && alert.WithdrawnAt == null);
        return new AreaSafetySnapshot(
            exposure?.Severity ?? "None",
            alertActive,
            exposure?.Highlighted ?? false);
    }

    public IReadOnlyList<AreaAlert> Alerts(Guid areaId, DateTimeOffset from, DateTimeOffset to) =>
        _db.Alerts
            .Where(alert => alert.AreaId == areaId
                && alert.RaisedAt <= to
                && (alert.WithdrawnAt == null || alert.WithdrawnAt >= from))
            .OrderBy(alert => alert.RaisedAt)
            .ThenBy(alert => alert.Id)
            .AsEnumerable()
            .Select(alert => new AreaAlert(alert.Id, alert.AreaId, alert.RaisedAt, alert.WithdrawnAt))
            .ToArray();

    public IReadOnlyList<AreaAction> Actions(Guid areaId, DateTimeOffset from, DateTimeOffset to) =>
        _db.Actions
            .Where(action => action.AreaId == areaId && action.RecordedAt >= from && action.RecordedAt <= to)
            .OrderBy(action => action.RecordedAt)
            .ThenBy(action => action.Id)
            .AsEnumerable()
            .Select(action => new AreaAction(action.Id, action.AreaId, action.Type, action.Succeeded, action.RecordedAt))
            .ToArray();
}
