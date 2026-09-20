// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Looks up the trusted host key fingerprint of an endpoint in the host-key pins of the SSH options (<see cref="SshOptions.HostKeyFingerprints"/>).
/// </summary>
/// <remarks>
/// <para>
/// The most specific entry wins: <c>host:port</c> (the bracket form <c>[ipv6]:port</c> for an IPv6 address), then <c>host@port</c>,
/// then the bare <c>host</c>, which pins every port of the host. An entry for the endpoint is authoritative: when it exists and does
/// not match the presented key the key is rejected, and the entry for the bare host is never consulted as a fallback.
/// </para>
/// <para>
/// <c>host@port</c> exists because <c>:</c> separates the levels of a configuration key: a <c>host:port</c> entry in appsettings, an
/// environment variable, or a command-line argument is not a dictionary key to the configuration binder and is silently dropped.
/// </para>
/// </remarks>
internal static class HostKeyPins
{
	/// <summary>Builds the endpoint form of a host and port.</summary>
	/// <param name="host">The host name or address.</param>
	/// <param name="port">The port.</param>
	/// <returns><c>host:port</c>, or <c>[host]:port</c> when <paramref name="host"/> is an IPv6 address written without brackets.</returns>
	internal static string EndpointKey(string host, int port)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		bool bareIpv6 = host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('[');
		return bareIpv6 ? $"[{host}]:{port}" : $"{host}:{port}";
	}

	/// <summary>Builds the configuration-safe endpoint form of a host and port.</summary>
	/// <param name="host">The host name or address.</param>
	/// <param name="port">The port.</param>
	/// <returns><c>host@port</c>.</returns>
	internal static string ConfigurationEndpointKey(string host, int port)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		return $"{host}@{port}";
	}

	/// <summary>Finds the trusted fingerprint of an endpoint.</summary>
	/// <param name="pins">The configured pins.</param>
	/// <param name="host">The host name or address.</param>
	/// <param name="port">The port.</param>
	/// <param name="fingerprint">The configured fingerprint, as written, when found.</param>
	/// <returns><see langword="true"/> when an entry for the endpoint, or else for the host, exists.</returns>
	internal static bool TryGet(IReadOnlyDictionary<string, string> pins, string host, int port, [NotNullWhen(true)] out string? fingerprint)
	{
		ArgumentNullException.ThrowIfNull(pins);
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		return pins.TryGetValue(EndpointKey(host, port), out fingerprint)
			|| pins.TryGetValue(ConfigurationEndpointKey(host, port), out fingerprint)
			|| pins.TryGetValue(host, out fingerprint);
	}

	/// <summary>Normalizes a SHA-256 host key fingerprint for comparison, tolerating the <c>SHA256:</c> prefix and base64 padding.</summary>
	/// <param name="fingerprint">The fingerprint to normalize.</param>
	/// <returns>The fingerprint without a leading <c>SHA256:</c> prefix and trailing base64 padding.</returns>
	/// <remarks>
	/// A fingerprint computed from a presented key is unpadded base64, while fingerprints copied from <c>ssh-keygen -lf</c> carry a <c>SHA256:</c> prefix
	/// and full padding. The comparison beyond this normalization is ordinal and case-sensitive: base64 is case-significant, so fingerprints are never lower-cased.
	/// </remarks>
	internal static string NormalizeFingerprint(string fingerprint)
	{
		ArgumentNullException.ThrowIfNull(fingerprint);

		ReadOnlySpan<char> span = fingerprint.AsSpan().Trim();
		if (span.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
		{
			span = span["SHA256:".Length..];
		}

		return span.TrimEnd('=').ToString();
	}

	/// <summary>Returns whether a trusted fingerprint is configured for an endpoint.</summary>
	/// <param name="pins">The configured pins.</param>
	/// <param name="host">The host name or address.</param>
	/// <param name="port">The port.</param>
	/// <returns><see langword="true"/> when an entry for the endpoint, or else for the host, exists.</returns>
	internal static bool Contains(IReadOnlyDictionary<string, string> pins, string host, int port) =>
		TryGet(pins, host, port, out _);
}
