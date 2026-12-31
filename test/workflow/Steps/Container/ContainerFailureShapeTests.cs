// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Refusals that stay, and variables that steer the docker command.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerFailureShapeTests
{
	[Theory]
	[InlineData("OTEL_EXPORTER_OTLP_ENDPOINT")]
	[InlineData("SSLKEYLOGFILE")]
	[InlineData("ProgramData")]
	public async Task AVariableOfSeveralLines_ThatSteersTheCommand_IsRefusedForGood(string name)
	{
		using ContainerStepsHost host = new();
		ContainerRunRequestV1 request = ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { [name] = "a\nb" } };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(request));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
		Assert.Empty(host.Engine.Calls);
	}
}
