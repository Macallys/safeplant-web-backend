using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using PlantMonitoring.Application.Services;
using PlantMonitoring.Domain.Entities;
using PlantMonitoring.Infrastructure.Persistence;
using SafetyActuation.Infrastructure.Persistence;
using SharedKernel.Domain;

namespace SafePlant.UnitTests.Integration;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SAFEPLANT_TEST_POSTGRES")))
            Skip = "Requires the isolated PostgreSQL service used by backend-tests.yml.";
    }
}

public sealed class AreaSafetyPersistenceTests
{
    [PostgresFact]
    public async Task Threshold_changes_close_and_reopen_alerts_using_latest_readings()
    {
        await using var plant = Plant();
        await using var safety = Safety();
        await plant.Database.MigrateAsync();
        await safety.Database.MigrateAsync();
        plant.Database.HasPendingModelChanges().Should().BeFalse();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        plant.Areas.Add(new IndustrialArea(id, $"Regression {id}", "CI", now));
        plant.CarbonDioxideReadings.Add(CarbonDioxideReading.Record(Guid.NewGuid(), "ci-sensor", id, 400, now));
        await plant.SaveChangesAsync();
        var clock = Mock.Of<IClock>(c => c.UtcNow == now);
        var areas = new EfAreaStore(plant);
        var thresholds = new EfThresholdStore(plant);
        var status = new EfAreaSafetyStatus(safety, areas, new EfReadingStore(plant), thresholds, clock);
        var configure = new ThresholdService(areas, thresholds, clock, 1, 50000, 1, 140, status);

        await configure.ConfigureAsync("Supervisor", "Mobile", id.ToString(), 300, 85, default);
        status.ForArea(id).AlertActive.Should().BeTrue();
        await configure.ConfigureAsync("Supervisor", "Mobile", id.ToString(), 1000, 85, default);
        status.ForArea(id).AlertActive.Should().BeFalse();
        status.ForArea(id).Severity.Should().Be("None");
        (await safety.Alerts.Where(a => a.AreaId == id).ToListAsync()).Should()
            .OnlyContain(a => a.WithdrawnAt != null);
        // Reaching the limit is exposure, matching the firmware's >= rule.
        await configure.ConfigureAsync("Supervisor", "Mobile", id.ToString(), 400, 85, default);
        status.ForArea(id).AlertActive.Should().BeTrue();
        await configure.ConfigureAsync("Supervisor", "Mobile", id.ToString(), 400, 85, default);
        (await safety.Alerts.CountAsync(a => a.AreaId == id && a.WithdrawnAt == null)).Should().Be(1);
        await configure.ConfigureAsync("Supervisor", "Mobile", id.ToString(), 401, 85, default);
        status.ForArea(id).AlertActive.Should().BeFalse();
        // Another request must observe the same persisted result.
        await using var reloaded = Safety();
        (await reloaded.Exposures.SingleAsync(e => e.AreaId == id)).Severity.Should().Be("None");
    }

    [PostgresFact]
    public async Task Archived_area_hides_devices_and_thresholds_but_preserves_readings_and_allows_name_reuse()
    {
        await using var plant = Plant();
        await plant.Database.MigrateAsync();
        var id = Guid.NewGuid();
        var name = $"Deleted regression {id}";
        var now = DateTimeOffset.UtcNow;
        plant.Areas.Add(new IndustrialArea(id, name, "CI", now));
        plant.Thresholds.Add(new AreaThresholds(id, 1000, 85, now));
        plant.Devices.Add(new AreaDevice(Guid.NewGuid(), id, $"ci-{id}", "Sensor"));
        plant.CarbonDioxideReadings.Add(CarbonDioxideReading.Record(Guid.NewGuid(), $"ci-{id}", id, 400, now));
        await plant.SaveChangesAsync();
        var service = new AreaService(new EfAreaStore(plant), Mock.Of<IClock>(c => c.UtcNow == now));
        await service.DeleteAsync("Supervisor", "Mobile", id.ToString(), default);
        plant.ChangeTracker.Clear();
        (await plant.Areas.AnyAsync(a => a.Id == id)).Should().BeFalse();
        (await plant.Devices.AnyAsync(d => d.AreaId == id)).Should().BeFalse();
        (await plant.Thresholds.AnyAsync(t => t.AreaId == id)).Should().BeFalse();
        (await plant.Areas.IgnoreQueryFilters().SingleAsync(a => a.Id == id)).IsDeleted.Should().BeTrue();
        (await plant.CarbonDioxideReadings.CountAsync(r => r.AreaId == id)).Should().Be(1);
        await service.CreateAsync("Supervisor", "Mobile", name, "New area", default);
        (await plant.Areas.CountAsync(a => a.Name == name)).Should().Be(1);
    }

    private static string Connection => Environment.GetEnvironmentVariable("SAFEPLANT_TEST_POSTGRES")!;
    private static PlantMonitoringDbContext Plant() => new(new DbContextOptionsBuilder<PlantMonitoringDbContext>()
        .UseNpgsql(Connection, o => o.MigrationsHistoryTable(PlantMonitoringDbContext.MigrationsHistoryTable)).Options);
    private static SafetyActuationDbContext Safety() => new(new DbContextOptionsBuilder<SafetyActuationDbContext>()
        .UseNpgsql(Connection, o => o.MigrationsHistoryTable(SafetyActuationDbContext.MigrationsHistoryTable)).Options);
}
