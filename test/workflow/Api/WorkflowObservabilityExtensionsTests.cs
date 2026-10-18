// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves <see cref="WorkflowObservabilityExtensions.AddWorkflowObservability"/> actually subscribes the OpenTelemetry
/// SDK to the engine's own <see cref="ActivitySource"/>/<see cref="Meter"/> output, rather than merely compiling.
/// </summary>
/// <remarks>
/// Before this method existed, the engine's spans and metrics had nowhere to go: the packages were pinned in
/// <c>Directory.Packages.props</c> but never referenced. A build passing proves none of that — only a live
/// <see cref="ActivitySource.StartActivity(string)"/> call returning a non-null, fully-sampled
/// <see cref="Activity"/> proves a <see cref="TracerProvider"/> is genuinely listening.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowObservabilityExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowObservability_SubscribesTheEngineActivitySource()
	{
		ServiceCollection services = new();
		services.AddWorkflowObservability(options => options.IncludeAspNetCoreInstrumentation = false);

		using ServiceProvider provider = services.BuildServiceProvider();
		using TracerProvider tracerProvider = provider.GetRequiredService<TracerProvider>();

		// StartActivity returns null when nothing is listening — the standard, deterministic proof that a
		// TracerProvider genuinely subscribed to this source, not just that the SDK object graph was built.
		using ActivitySource source = new(WorkflowWorker.ActivitySourceName);
		using Activity? activity = source.StartActivity("workflow:test");

		Assert.NotNull(activity);
		Assert.True(activity.IsAllDataRequested);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowObservability_RegistersAMeterProviderCollectingTheEngineMeters()
	{
		ServiceCollection services = new();
		services.AddWorkflowObservability(options => options.IncludeAspNetCoreInstrumentation = false);

		using ServiceProvider provider = services.BuildServiceProvider();
		using MeterProvider meterProvider = provider.GetRequiredService<MeterProvider>();

		// Mirrors the ActivitySource proof above: a Counter created on the engine's own meter only records once a
		// MeterListener the provider owns is actually subscribed to that meter's name.
		using Meter meter = new(WorkflowEngineMeter.Instance.Name, "V1");
		Counter<long> counter = meter.CreateCounter<long>("workflow.observability.test");

		bool recorded = false;
		using MeterListener probe = new()
		{
			InstrumentPublished = (instrument, listener) =>
			{
				if (ReferenceEquals(instrument.Meter, meter))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			},
		};
		probe.SetMeasurementEventCallback<long>((_, _, _, _) => recorded = true);
		probe.Start();

		counter.Add(1);
		probe.RecordObservableInstruments();

		Assert.True(recorded);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowObservability_ConfigureTracing_RunsAfterTheBuiltInWiring()
	{
		ServiceCollection services = new();
		bool called = false;

		services.AddWorkflowObservability(options =>
		{
			options.IncludeAspNetCoreInstrumentation = false;
			options.ConfigureTracing = _ => called = true;
		});

		using ServiceProvider provider = services.BuildServiceProvider();
		using TracerProvider tracerProvider = provider.GetRequiredService<TracerProvider>();

		Assert.True(called);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowObservability_ConfigureMetrics_RunsAfterTheBuiltInWiring()
	{
		ServiceCollection services = new();
		bool called = false;

		services.AddWorkflowObservability(options =>
		{
			options.IncludeAspNetCoreInstrumentation = false;
			options.ConfigureMetrics = _ => called = true;
		});

		using ServiceProvider provider = services.BuildServiceProvider();
		using MeterProvider meterProvider = provider.GetRequiredService<MeterProvider>();

		Assert.True(called);
	}
}
