namespace SafetyActuation.Domain.Services;

public interface IPlantOverrideLink
{
    Task SendAsync(Guid areaId, string actuatorType, string runState, CancellationToken cancellationToken);

    /// <summary>Tells the plant to hand the actuator back to the automatic loop.</summary>
    Task ReleaseAsync(Guid areaId, string actuatorType, CancellationToken cancellationToken);
}
