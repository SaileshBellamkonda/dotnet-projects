// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Configures <see cref="WorkflowObservabilityExtensions.AddWorkflowObservability"/>.
/// </summary>
public sealed class WorkflowObservabilityOptions
{
	/// <summary>Gets or sets the <c>service.name</c> resource attribute every exported span and metric carries.</summary>
	public string ServiceName { get; set; } = "GoldBull.Workflow";

	/// <summary>
	/// Gets or sets whether ASP.NET Core request spans and metrics are collected alongside the engine's own.
	/// </summary>
	/// <remarks>Defaults to <see langword="true"/>: a host calling this extension already hosts an ASP.NET Core app — this project carries a hard <c>FrameworkReference</c> to it.</remarks>
	public bool IncludeAspNetCoreInstrumentation { get; set; } = true;

	/// <summary>Gets or sets the OTLP collector endpoint to export to, or <see langword="null"/> to export nothing over OTLP.</summary>
	/// <remarks>
	/// <see langword="null"/> by default: this class's whole point is that spans and metrics the engine already
	/// produces reach an exporter without a host hand-wiring the SDK, but the choice of collector — and whether one
	/// is configured at all — is genuinely per-deployment, not something this library can default sensibly.
	/// </remarks>
	public Uri? OtlpEndpoint { get; set; }

	/// <summary>Gets or sets additional tracing configuration, run after this method's own — e.g. a host that uses PostgreSQL adding <c>tracing.AddNpgsql()</c> itself.</summary>
	/// <remarks>
	/// This library never chooses a storage provider (see <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowApi"/>'s
	/// own remarks), so it cannot call <c>AddNpgsql()</c> on the caller's behalf without dragging
	/// <c>Npgsql.OpenTelemetry</c> into every consumer regardless of which provider — or whether any — they chose.
	/// This hook is the seam a host uses instead.
	/// </remarks>
	public Action<TracerProviderBuilder>? ConfigureTracing { get; set; }

	/// <summary>Gets or sets additional metrics configuration, run after this method's own.</summary>
	/// <remarks>See <see cref="ConfigureTracing"/> — the same provider-agnostic reasoning applies to metrics.</remarks>
	public Action<MeterProviderBuilder>? ConfigureMetrics { get; set; }
}
