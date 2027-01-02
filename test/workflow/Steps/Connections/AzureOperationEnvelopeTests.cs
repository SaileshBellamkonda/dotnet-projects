// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Connections.Internal;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>What reaches the workflow history of an unexpected failure.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureOperationEnvelopeTests
{
	[Fact]
	public async Task AnUnexpectedFailure_KeepsOnlyItsType()
	{
		int failures = 0;
		using MeterListener listener = new();
		listener.InstrumentPublished = static (instrument, subscriber) =>
		{
			if (instrument.Name == "step.connections_get_azure_operation.failures")
			{
				subscriber.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref failures, (int)value));
		listener.Start();
		AzureOperationSteps steps = new(new Failing(new NotSupportedException("server-text")), null!, null!, TimeProvider.System);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetAzureOperationV1Async(
			new GetAzureOperationRequest { ConnectionName = "crm", OperationUrl = "https://example.com/operations/1" },
			cancellationToken: TestContext.Current.CancellationToken));

		Assert.Equal("Connections/GetAzureOperation failed with NotSupportedException.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.True(failures > 0);
	}

	private sealed class Failing(Exception failure) : IConnectionSource
	{
		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken) => ValueTask.FromException<ConnectionDefinition?>(failure);
	}
}
