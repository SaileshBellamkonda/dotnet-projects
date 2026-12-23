// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>The settings of an endpoint, checked and copied when it starts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed record SshHttpConnectSettings(
	SshForwardingEndpoint Binding,
	ISshHttpConnectAuthenticator? Authenticator,
	IReadOnlyList<SshForwardingEndpoint> AllowedTargets,
	int MaximumRequestHeaderLength,
	TimeSpan HandshakeTimeout,
	int MaximumPendingClients,
	TimeProvider TimeProvider,
	ILogger? Logger)
{
	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	// What a field value can be written with here: visible US-ASCII, the space and the tab.
	private static readonly SearchValues<char> FieldCharacters =
		SearchValues.Create("\t !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

	public static SshHttpConnectSettings Of(SshHttpConnectForwardingOptions options)
	{
		SshForwardingEndpoint binding = options.Binding;
		ISshHttpConnectAuthenticator? authenticator = options.Authenticator;

		if (authenticator is null && !IsLoopback(binding.Address))
		{
			throw new ArgumentException("An endpoint that other hosts can reach needs an authenticator.", nameof(options));
		}

		if (authenticator is not null && !IsFieldValue(authenticator.Challenge))
		{
			throw new ArgumentException("The challenge of the authenticator must be a field value on one line.", nameof(options));
		}

		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));

		if (options.HandshakeTimeout <= TimeSpan.Zero || options.HandshakeTimeout > LongestTimeout
			|| options.MaximumPendingClients < 1 || options.MaximumRequestHeaderLength < 1)
		{
			throw new ArgumentException(
				"The handshake time, the number of waiting clients and the header length must be positive.", nameof(options));
		}

		return new SshHttpConnectSettings(
			binding,
			authenticator,
			[.. options.AllowedTargets],
			options.MaximumRequestHeaderLength,
			options.HandshakeTimeout,
			options.MaximumPendingClients,
			options.TimeProvider,
			options.Logger);
	}

	public static bool IsFieldValue(string? value) =>
		!string.IsNullOrEmpty(value) && !value.AsSpan().ContainsAnyExcept(FieldCharacters);

	public bool Allows(SshForwardingEndpoint target) =>
		AllowedTargets.Count == 0
		|| AllowedTargets.Any(allowed => allowed.Port == target.Port
			&& string.Equals(Canonical(allowed.Address), target.Address, StringComparison.OrdinalIgnoreCase));

	// An IPv6 address has many spellings, and the target of a request arrives in the shortest one. Other addresses are
	// compared as written: an IPv4 address with leading zeros is read in one way here and can be read in another there.
	private static string? Canonical(string? address) =>
		address?.Contains(':', StringComparison.Ordinal) == true && IPAddress.TryParse(address, out IPAddress? literal)
			? literal.ToString()
			: address;

	// The names and addresses that the listener binds to loopback addresses only. Any other name counts as reachable,
	// whatever it resolves to now.
	private static bool IsLoopback(string? address) =>
		string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(address, out IPAddress? literal)
			&& IPAddress.IsLoopback(literal.IsIPv4MappedToIPv6 ? literal.MapToIPv4() : literal));
}
