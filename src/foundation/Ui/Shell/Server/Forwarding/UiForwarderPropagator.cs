// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.Forwarding;

/// <summary>
/// Writes the trace of this host into a forwarded call and leaves its baggage out. The tracing of the host reads the
/// baggage of the browser's request, and would otherwise send it on although the forwarder left the header behind.
/// </summary>
/// <param name="inner">The propagator that writes the trace.</param>
internal sealed class UiForwarderPropagator(DistributedContextPropagator inner) : DistributedContextPropagator
{
	private const string BAGGAGE_HEADER = "baggage";
	private const string LEGACY_BAGGAGE_HEADER = "Correlation-Context";

	/// <inheritdoc/>
	public override IReadOnlyCollection<string> Fields => inner.Fields;

	/// <inheritdoc/>
	public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
	{
		if (setter is null)
		{
			return;
		}

		inner.Inject(activity, carrier, (target, name, value) =>
		{
			if (!string.Equals(name, BAGGAGE_HEADER, StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(name, LEGACY_BAGGAGE_HEADER, StringComparison.OrdinalIgnoreCase))
			{
				setter(target, name, value);
			}
		});
	}

	/// <inheritdoc/>
	public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState)
		=> inner.ExtractTraceIdAndState(carrier, getter, out traceId, out traceState);

	/// <inheritdoc/>
	public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter)
		=> inner.ExtractBaggage(carrier, getter);
}
