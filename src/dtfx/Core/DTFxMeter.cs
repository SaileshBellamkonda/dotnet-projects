// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides a centralized, thread-safe telemetry meter for the Durable Task Framework product's orchestrations and activities.
/// </summary>
/// <remarks>
/// <para>
/// Singleton meter initialized with name "GoldBull.DTFx" for standardized metric collection. A host that supplies an
/// <see cref="IMeterFactory"/> gets a meter of the same name from the factory instead, so the instruments are owned by the host's
/// telemetry pipeline.
/// </para>
/// <para>
/// Instruments created from this meter never carry the identifier of an orchestration instance or execution as a tag; those belong on
/// spans and in log scopes.
/// </para>
/// </remarks>
/// <seealso cref="Meter"/>
public sealed class DTFxMeter() : Meter(METER_NAME, "V1")
{
	/// <summary>The name of the meter, shared by every instrument of the DTFx product.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	public const string METER_NAME = "GoldBull.DTFx";

	/// <summary>
	/// Gets the singleton instance of the DTFx meter for telemetry collection.
	/// </summary>
	/// <value>
	/// A <see cref="Meter"/> instance named <c>GoldBull.DTFx</c>.
	/// </value>
	/// <remarks>
	/// Do not dispose this instance during application lifetime.
	/// </remarks>
	public static readonly Meter Instance = new DTFxMeter();

	/// <summary>
	/// Prevents disposal of the shared DTFx meter instance to maintain telemetry consistency.
	/// </summary>
	/// <param name="disposing">Indicates whether the method is called from <see cref="IDisposable.Dispose()"/>.</param>
	/// <remarks>
	/// Intentionally does not call base dispose to keep the meter instance alive for application lifetime.
	/// </remarks>
	[SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "Disposal is intentionally suppressed to maintain the singleton meter instance for the application lifetime.")]
	protected override void Dispose(bool disposing) { }
}
