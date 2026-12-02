using DeviceEdgeManagement.Domain.Interfaces;
using DeviceEdgeManagement.Domain.Services;
using DeviceEdgeManagement.Infrastructure;
using DeviceEdgeManagement.Infrastructure.Mqtt;
using FluentAssertions;
using Moq;
using SharedKernel.Application;
using SharedKernel.Domain;

namespace SafePlant.UnitTests.Application;

public sealed class RestoreAutomaticTests
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Mock<IPlantLocalStore> _store = new();
    private readonly Mock<IActuatorPublisher> _publisher = new();
    private readonly PlantOverrideReceiver _receiver;
    private AreaUpdate? _update;
    public RestoreAutomaticTests()
    {
        var now = DateTimeOffset.UtcNow;
        var settings = new PlantEdgeSettings("localhost", 1883, new Uri("http://localhost"), "test-key", "Data Source=:memory:");
        _receiver = new PlantOverrideReceiver(settings, _store.Object, _publisher.Object, Mock.Of<IClock>(c => c.UtcNow == now));
        _store.Setup(s => s.ReadLoopAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[] {
            new AreaLoopState(_id, 1000, 85,
                new LocalReading(_id, "carbonDioxide", "sensor", 1500, null, null, now),
                new LocalReading(_id, "noise", "sensor", null, 40, null, now),
                new LocalReading(_id, "presence", "sensor", null, null, "Detected", now),
                new LocalExposure(_id, "Medium", false), [],
                new[] { "Extractor", "Siren", "Barrier" }.Select(t => new LocalActuator(Guid.NewGuid(), _id, t,
                    t == "Barrier" ? "Retracted" : "Off", "Overridden", now)).ToArray(), []) });
        _publisher.Setup(p => p.PublishAsync(_id, It.IsAny<string>(), It.IsAny<string>(), "Auto", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _store.Setup(s => s.ApplyUpdateAsync(It.IsAny<AreaUpdate>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<AreaUpdate, string, CancellationToken>((u, _, _) => _update = u).Returns(Task.CompletedTask);
    }
    private string Body(string type) => System.Text.Json.JsonSerializer.Serialize(new {areaId = _id, actuatorType = type});
    [Fact]
    public async Task All_releases_manual_mode_and_recalculates_targets_instead_of_forcing_off()
    {
        await _receiver.RestoreAutomaticAsync("test-key", Body("All"), default);
        _update!.Actuators.Should().HaveCount(3).And.OnlyContain(a => a.Mode == "Auto");
        _update.Actuators.Single(a => a.Type == "Extractor").RunState.Should().Be("On");
        _update.Actuators.Single(a => a.Type == "Siren").RunState.Should().Be("On");
        _update.Actuators.Single(a => a.Type == "Barrier").RunState.Should().Be("Retracted");
        _update.Actions.Should().OnlyContain(a => a.Succeeded);
    }
    [Fact]
    public async Task One_actuator_does_not_release_other_manual_overrides()
    {
        await _receiver.RestoreAutomaticAsync("test-key", Body("Extractor"), default);
        _update!.Actuators.Should().ContainSingle(a => a.Type == "Extractor" && a.Mode == "Auto");
        _publisher.Verify(p => p.PublishAsync(_id, "Siren", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task Failed_publication_does_not_claim_manual_control_was_released()
    {
        _publisher.Setup(p => p.PublishAsync(_id, "Extractor", It.IsAny<string>(), "Auto", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var act = () => _receiver.RestoreAutomaticAsync("test-key", Body("Extractor"), default);
        (await act.Should().ThrowAsync<AppException>()).Which.Code.Should().Be("edge_unreachable");
        _update!.Actuators.Should().BeEmpty();
        _update.Actions.Should().ContainSingle(a => !a.Succeeded);
    }
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"areaId\":7,\"actuatorType\":\"All\"}")]
    [InlineData("[]")]
    public async Task Malformed_body_is_rejected_without_publication(string body)
    {
        var act = () => _receiver.RestoreAutomaticAsync("test-key", body, default);
        (await act.Should().ThrowAsync<AppException>()).Which.StatusCode.Should().Be(422);
        _publisher.VerifyNoOtherCalls();
    }
    [Fact]
    public async Task Missing_key_is_rejected_without_publication()
    {
        var act = () => _receiver.RestoreAutomaticAsync(null, Body("All"), default);
        (await act.Should().ThrowAsync<AppException>()).Which.StatusCode.Should().Be(401);
        _publisher.VerifyNoOtherCalls();
    }
}
