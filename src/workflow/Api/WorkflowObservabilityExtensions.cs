// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Wires the engine's own <see cref="System.Diagnostics.Activity"/>/<see cref="System.Diagnostics.Metrics.Meter"/>
/// output into the OpenTelemetry SDK.
/// </summary>
/// <remarks>
/// The engine has always emitted spans (<see cref="WorkflowWorker.ActivitySourceName"/>) and metrics
/// (<see cref="GoldBull.Workflow.Engine.WorkflowEngineMeter"/>, <see cref="GoldBull.Workflow.WorkflowInfrastructureMeter"/>)
/// — without an OpenTelemetry SDK registered to collect them, every
/// signal is produced into a void. This is a single opt-in call rather than something <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowApi"/>
/// does unconditionally, for the same reason that method registers no storage provider: exporting telemetry
/// somewhere, and to where, is a per-deployment choice this library cannot make on a host's behalf.
/// </remarks>
public static class WorkflowObservabilityExtensions
{
	/// <summary>Registers an OpenTelemetry <see cref="TracerProvider"/> and <see cref="MeterProvider"/> collecting the workflow engine's own signals.</summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="configure">Configures the OTLP endpoint, resource service name, and any additional provider-specific instrumentation (e.g. <c>AddNpgsql()</c>) a host wants alongside the engine's own.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Tracing collects <see cref="WorkflowWorker.ActivitySourceName"/> — the engine's one
	/// <see cref="System.Diagnostics.ActivitySource"/>, covering every dispatcher and <c>WorkflowClient</c> span —
	/// plus ASP.NET Core request spans when <see cref="WorkflowObservabilityOptions.IncludeAspNetCoreInstrumentation"/>
	/// is set (the default). Metrics collects both engine meters: <see cref="GoldBull.Workflow.Engine.WorkflowEngineMeter"/>
	/// (dispatch/turn/step/entity instruments) and <see cref="GoldBull.Workflow.WorkflowInfrastructureMeter"/> (the
	/// pre-built step libraries'), and the API's own meter, which counts refused chat decisions. Neither provider exports anywhere unless
	/// <see cref="WorkflowObservabilityOptions.OtlpEndpoint"/> is set — an unconfigured call still lets an
	/// in-process test listener (<see cref="System.Diagnostics.ActivityListener"/>/
	/// <see cref="System.Diagnostics.Metrics.MeterListener"/>) observe the same signals without a live collector.
	/// </remarks>
	public static IServiceCollection AddWorkflowObservability(this IServiceCollection services, Action<WorkflowObservabilityOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		WorkflowObservabilityOptions options = new();
		configure?.Invoke(options);

		services.AddOpenTelemetry()
			.ConfigureResource(resource => resource.AddService(options.ServiceName))
			.WithTracing(tracing =>
			{
				tracing.AddSource(WorkflowWorker.ActivitySourceName);

				if (options.IncludeAspNetCoreInstrumentation)
				{
					tracing.AddAspNetCoreInstrumentation();
				}

				if (options.OtlpEndpoint is not null)
				{
					tracing.AddOtlpExporter(otlp => otlp.Endpoint = options.OtlpEndpoint);
				}

				options.ConfigureTracing?.Invoke(tracing);
			})
			.WithMetrics(metrics =>
			{
				metrics.AddMeter(WorkflowEngineMeter.Instance.Name, WorkflowInfrastructureMeter.Instance.Name, WorkflowChatApprovalService.METER_NAME);

				if (options.IncludeAspNetCoreInstrumentation)
				{
					metrics.AddAspNetCoreInstrumentation();
				}

				if (options.OtlpEndpoint is not null)
				{
					metrics.AddOtlpExporter(otlp => otlp.Endpoint = options.OtlpEndpoint);
				}

				options.ConfigureMetrics?.Invoke(metrics);
			});

		return services;
	}
}
