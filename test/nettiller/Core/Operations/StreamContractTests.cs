// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The stream scenarios of the endpoint contract on the operation runner, for a line protocol on in-memory channels and a scripted source of events.
/// </summary>
/// <remarks>The scenario of the instruments is marked <c>Category=Pending</c> while the stream instruments are not recorded.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StreamContractTests
{
	/// <summary>Gets the names of the stream scenarios that the runner keeps.</summary>
	public static TheoryData<string> Scenarios =>
	[
		"Stream_IsRefusedAtOpen_ByPolicy",
		"Stream_OverflowFails_ByDefault",
		"Stream_DisposeEndsAudit",
		"LostLease_CancelsInFlightOperationsAndStreams",
		"Stream_UsesItsOwnPoolGroup",
		"Stream_Cancellation_ReturnsWithinTheBound",
	];

	/// <summary>Verifies that the runner keeps one stream scenario.</summary>
	/// <param name="name">The scenario.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public Task Scenario_AgainstTheRunner_Holds(string name) => RunAsync(name);

	/// <summary>Verifies that the runner records the instruments of a stream.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Pending")]
	public Task MetricsScenario_AgainstTheRunner_Holds() => RunAsync("Stream_FeedsMetrics");

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness is disposed by the await using.")]
	private static async Task RunAsync(string name)
	{
		await using EchoEndpointContractHarness harness = EchoEndpointContractHarness.Create(supportsStreams: true);

		await EndpointContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken);
	}
}
