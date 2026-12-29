// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>The options of an endpoint as they were when it started, checked.</summary>
/// <remarks>Specification: RFC 1928 section 3.</remarks>
internal sealed record SshSocks5Settings(
	SshForwardingEndpoint Binding,
	IReadOnlyList<ISshSocks5Authenticator> Authenticators,
	TimeSpan HandshakeTimeout,
	int MaximumPendingClients,
	TimeProvider TimeProvider,
	ILogger? Logger)
{
	private const byte PASSWORD_METHOD = 2;
	private const byte FIRST_PRIVATE_METHOD = 0x80;
	private const byte LAST_PRIVATE_METHOD = 0xfe;

	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	/// <summary>Takes a copy of the options, so that a later change of them changes nothing of a running endpoint.</summary>
	/// <exception cref="ArgumentException">Thrown when the options cannot be served.</exception>
	public static SshSocks5Settings Of(SshSocks5ForwardingOptions options)
	{
		SshForwardingEndpoint binding = options.Binding;
		ISshSocks5Authenticator[] authenticators = [.. options.Authenticators];
		HashSet<byte> methods = [];

		if (!authenticators.All(method => method is not null
			&& method.Method is PASSWORD_METHOD or (>= FIRST_PRIVATE_METHOD and <= LAST_PRIVATE_METHOD)
			&& methods.Add(method.Method)))
		{
			throw new ArgumentException("Each authenticator needs a method of its own: 2, or from 0x80 to 0xFE.", nameof(options));
		}

		if (authenticators.Length == 0 && !IsLoopback(binding.Address))
		{
			throw new ArgumentException("An endpoint that other hosts can reach needs an authenticator.", nameof(options));
		}

		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));

		if (options.HandshakeTimeout <= TimeSpan.Zero || options.HandshakeTimeout > LongestTimeout || options.MaximumPendingClients < 1)
		{
			throw new ArgumentException("The handshake time and the number of waiting clients must be positive.", nameof(options));
		}

		return new SshSocks5Settings(
			binding, authenticators, options.HandshakeTimeout, options.MaximumPendingClients, options.TimeProvider, options.Logger);
	}

	// The names and addresses that the listener binds to loopback addresses only. Any other name counts as reachable,
	// whatever it resolves to now.
	private static bool IsLoopback(string? address) =>
		string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(address, out IPAddress? literal)
			&& IPAddress.IsLoopback(literal.IsIPv4MappedToIPv6 ? literal.MapToIPv4() : literal));
}
