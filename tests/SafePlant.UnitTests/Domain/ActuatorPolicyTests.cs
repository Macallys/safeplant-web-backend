using FluentAssertions;
using SafetyActuation.Domain.Services;

namespace SafePlant.UnitTests.Domain;

public sealed class ActuatorPolicyTests
{
    [Fact]
    public void Barrier_deploys_only_when_area_is_empty_and_there_is_excess()
    {
        var fromGas = ActuatorPolicy.Targets(true, true, false, false, ActuatorPolicy.Cleared);
        var fromNoise = ActuatorPolicy.Targets(false, false, true, true, ActuatorPolicy.Cleared);

        fromGas.Should().ContainSingle(t => t.Type == ActuatorPolicy.Barrier && t.RunState == ActuatorPolicy.Deployed);
        fromNoise.Should().ContainSingle(t => t.Type == ActuatorPolicy.Barrier && t.RunState == ActuatorPolicy.Deployed);
    }

    [Fact]
    public void Barrier_stays_open_when_area_is_empty_but_there_is_no_excess()
    {
        var targets = ActuatorPolicy.Targets(true, false, true, false, ActuatorPolicy.Cleared);

        targets.Should().ContainSingle(t => t.Type == ActuatorPolicy.Barrier && t.RunState == ActuatorPolicy.Retracted);
    }

    [Fact]
    public void Barrier_stays_open_when_people_are_present_even_with_excess()
    {
        var targets = ActuatorPolicy.Targets(true, true, true, true, ActuatorPolicy.Detected);

        targets.Should().ContainSingle(t => t.Type == ActuatorPolicy.Barrier && t.RunState == ActuatorPolicy.Retracted);
    }

    [Fact]
    public void Barrier_opens_as_soon_as_people_are_detected()
    {
        var targets = ActuatorPolicy.Targets(false, false, false, false, ActuatorPolicy.Detected);

        targets.Should().ContainSingle(t => t.Type == ActuatorPolicy.Barrier && t.RunState == ActuatorPolicy.Retracted);
    }

    [Fact]
    public void Barrier_is_untouched_without_presence_or_without_a_known_excess()
    {
        var noPresence = ActuatorPolicy.Targets(true, true, true, true, null);
        var emptyButUnknown = ActuatorPolicy.Targets(true, false, false, false, ActuatorPolicy.Cleared);

        noPresence.Should().NotContain(t => t.Type == ActuatorPolicy.Barrier);
        emptyButUnknown.Should().NotContain(t => t.Type == ActuatorPolicy.Barrier);
    }

    [Fact]
    public void Extractor_follows_only_co2()
    {
        var on = ActuatorPolicy.Targets(true, true, true, true, ActuatorPolicy.Cleared);
        var off = ActuatorPolicy.Targets(true, false, true, true, ActuatorPolicy.Detected);
        var unknown = ActuatorPolicy.Targets(false, true, true, true, ActuatorPolicy.Detected);

        on.Should().ContainSingle(t => t.Type == ActuatorPolicy.Extractor && t.RunState == ActuatorPolicy.On);
        off.Should().ContainSingle(t => t.Type == ActuatorPolicy.Extractor && t.RunState == ActuatorPolicy.Off);
        unknown.Should().NotContain(t => t.Type == ActuatorPolicy.Extractor);
    }

    [Fact]
    public void Siren_turns_On_only_when_people_are_exposed_to_gas_or_noise()
    {
        var gas = ActuatorPolicy.Targets(true, true, false, false, ActuatorPolicy.Detected);
        var noise = ActuatorPolicy.Targets(false, false, true, true, ActuatorPolicy.Detected);

        gas.Should().ContainSingle(t => t.Type == ActuatorPolicy.Siren && t.RunState == ActuatorPolicy.On);
        noise.Should().ContainSingle(t => t.Type == ActuatorPolicy.Siren && t.RunState == ActuatorPolicy.On);
    }

    [Fact]
    public void Siren_stays_Off_without_people_or_without_excess()
    {
        var emptyAndLoud = ActuatorPolicy.Targets(true, true, true, true, ActuatorPolicy.Cleared);
        var peopleButQuiet = ActuatorPolicy.Targets(true, false, true, false, ActuatorPolicy.Detected);

        emptyAndLoud.Should().ContainSingle(t => t.Type == ActuatorPolicy.Siren && t.RunState == ActuatorPolicy.Off);
        peopleButQuiet.Should().ContainSingle(t => t.Type == ActuatorPolicy.Siren && t.RunState == ActuatorPolicy.Off);
    }

    [Fact]
    public void Siren_is_untouched_until_presence_and_excess_are_known()
    {
        var noiseWithoutPeople = ActuatorPolicy.Targets(false, false, true, false, null);
        var peopleWithoutExcess = ActuatorPolicy.Targets(true, false, false, false, ActuatorPolicy.Detected);

        noiseWithoutPeople.Should().NotContain(t => t.Type == ActuatorPolicy.Siren);
        peopleWithoutExcess.Should().NotContain(t => t.Type == ActuatorPolicy.Siren);
    }

    [Theory]
    [InlineData("Extractor", "On", true)]
    [InlineData("Extractor", "Off", true)]
    [InlineData("Siren", "On", true)]
    [InlineData("Barrier", "Deployed", true)]
    [InlineData("Barrier", "Retracted", true)]
    [InlineData("Barrier", "Failed", false)]
    [InlineData("Extractor", "Failed", false)]
    [InlineData("Unknown", "On", false)]
    public void IsValidPair_matches_override_contract(string type, string runState, bool expected)
    {
        ActuatorPolicy.IsValidPair(type, runState).Should().Be(expected);
    }
}
