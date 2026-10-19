// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Pins what outside code depends on in <see cref="WorkflowInfrastructureMeter"/>: the name and the version that exporters and dashboards subscribe
/// by, and the shared instance that survives a dispose. Nothing else in the test suite fixes the strings, so a typo in a rename
/// would pass every other test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowInfrastructureMeterTests
{
	/// <summary>
	/// The shared instance keeps the name and the version the step libraries and stores is subscribed to by.
	/// </summary>
	[Fact]
	public void Instance_HasTheNameAndVersionExportersSubscribeTo()
	{
		// Arrange
		Meter meter = WorkflowInfrastructureMeter.Instance;

		// Act
		(string Name, string? Version) identity = (meter.Name, meter.Version);

		// Assert
		Assert.Equal(("GoldBull.Workflow.Infrastructure", "V0"), identity);
	}

	/// <summary>
	/// Disposing the shared instance does nothing, so an instrument created before still publishes.
	/// </summary>
	[Fact]
	public void Dispose_OfTheSharedInstance_KeepsItsInstrumentsPublishing()
	{
		// Arrange
		Meter meter = WorkflowInfrastructureMeter.Instance;
		string instrumentName = "test.dispose." + Guid.NewGuid().ToString("N");
		Counter<int> counter = meter.CreateCounter<int>(instrumentName);
		int total = 0;
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, subscriber) =>
		{
			if (instrument.Name == instrumentName)
			{
				subscriber.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<int>((instrument, measurement, _, _) =>
		{
			if (instrument.Name == instrumentName)
			{
				total += measurement;
			}
		});
		listener.Start();

		// Act
		meter.Dispose();
		counter.Add(3);

		// Assert
		Assert.Equal(3, total);
	}
}
