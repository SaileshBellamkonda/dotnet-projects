// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Provides a centralized, thread-safe telemetry meter for the workflow engine's own components.
/// </summary>
/// <remarks>
/// <para>
/// Singleton meter initialized with name "GoldBull.Workflow.Engine" and version "V0" for standardized metric collection.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Thread-safe metrics collection for the workflow engine</item>
///   <item>Standardized naming and versioning</item>
///   <item>Integration with OpenTelemetry and Prometheus</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var counter = WorkflowEngineMeter.Instance.CreateCounter&lt;int&gt;(&quot;request_count&quot;);
/// counter.Add(1, new KeyValuePair&lt;string, object?&gt;(&quot;endpoint&quot;, &quot;/api/users&quot;));
/// </code>
/// </example>
/// <seealso cref="Meter"/>
/// <seealso href="https://opentelemetry.io/docs/"/>
public sealed class WorkflowEngineMeter() : Meter("GoldBull.Workflow.Engine", "V0")
{
	/// <summary>
	/// Gets the singleton instance of the workflow engine meter for telemetry collection.
	/// </summary>
	/// <value>
	/// A <see cref="Meter"/> instance configured for GoldBull.Workflow.Engine telemetry.
	/// </value>
	/// <remarks>
	/// Do not dispose this instance during application lifetime.
	/// </remarks>
	public static readonly Meter Instance = new WorkflowEngineMeter();

	/// <summary>
	/// Prevents disposal of the shared workflow engine meter instance to maintain telemetry consistency.
	/// </summary>
	/// <param name="disposing">Indicates whether the method is called from <see cref="IDisposable.Dispose()"/>.</param>
	/// <remarks>
	/// Intentionally does not call base dispose to keep the meter instance alive for application lifetime.
	/// </remarks>
	[SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "Disposal is intentionally suppressed to maintain the singleton meter instance for the application lifetime.")]
	protected override void Dispose(bool disposing) { }
}
