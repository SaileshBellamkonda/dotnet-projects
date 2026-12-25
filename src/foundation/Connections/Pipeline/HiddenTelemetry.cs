// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Connections.Pipeline;

/// <summary>Keeps an address that is a secret out of what .NET says about the requests sent to it.</summary>
internal static class HiddenTelemetry
{
	// One meter for every such handler: it has the instruments of .NET under another name, and lives as long as the process
	private static readonly Meter _meter = new("GoldBull.Connections.HiddenAddress");

	private static readonly OtherName _meterFactory = new();

	/// <summary>Whether a setting is a secret reference.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <returns><see langword="true"/> when the value starts with <c>secret:</c>.</returns>
	public static bool IsReference(ConnectionDefinition connection, string key) =>
		connection.Settings.TryGetValue(key, out string? value) && value.StartsWith("secret:", StringComparison.Ordinal);

	/// <summary>Silences the transport of a handler before its first request.</summary>
	/// <param name="guarded">A handler of <c>OutboundAddressGuard.CreateHandler</c>.</param>
	/// <param name="address">
	/// <see langword="true"/> when the address is a secret, so that the metrics of the transport go under another name too;
	/// <see langword="false"/> when only the query is.
	/// </param>
	/// <exception cref="InvalidOperationException">Thrown when the transport of the handler cannot be reached, so nothing is sent unsilenced.</exception>
	/// <remarks>
	/// Without a propagator the handler makes no activity of a request, which would carry the path. Host and port can still appear in the telemetry of
	/// the connections and of name resolution.
	/// </remarks>
	public static void Apply(HttpMessageHandler guarded, bool address)
	{
		if (guarded is not DelegatingHandler { InnerHandler: SocketsHttpHandler transport })
		{
			throw new InvalidOperationException("The transport of the guarded handler cannot be reached.");
		}

		transport.ActivityHeadersPropagator = null;
		if (address)
		{
			transport.MeterFactory = _meterFactory;
		}
	}

	private sealed class OtherName : IMeterFactory
	{
		public Meter Create(MeterOptions options) => _meter;

		public void Dispose()
		{
			// The meter is shared and stays
		}
	}
}
