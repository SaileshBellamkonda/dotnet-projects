// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The identity under which the sessions of a device are counted.
/// </summary>
/// <remarks>
/// <para>
/// A caller that knows the device by a stable key gives it as <see cref="DeviceTarget.DeviceKey"/>; every other caller is identified by the endpoint the connection will use, <c>host:port</c> (an IPv6
/// address in brackets), so two targets for one endpoint are one device. The identity is compared ignoring case by the lease coordinator and is never a metric tag.
/// </para>
/// </remarks>
internal static class DeviceIdentity
{
	/// <summary>The most characters of a device key.</summary>
	internal const int MAX_KEY_LENGTH = 512;

	/// <summary>Builds the identity of a device.</summary>
	/// <param name="host">The resolved host.</param>
	/// <param name="port">The resolved port.</param>
	/// <param name="deviceKey">The device key of the target, trimmed, or <see langword="null"/>.</param>
	/// <returns>The device key when there is one, else the endpoint.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/> and there is no device key.</exception>
	/// <exception cref="ArgumentException"><paramref name="host"/> is blank and there is no device key.</exception>
	internal static string KeyOf(string host, int port, string? deviceKey) => deviceKey ?? EndpointOf(host, port);

	/// <summary>Builds the endpoint form of a host and port: <c>host:port</c>, with brackets around an IPv6 address that has none.</summary>
	/// <param name="host">The resolved host.</param>
	/// <param name="port">The resolved port.</param>
	/// <returns><c>host:port</c>, or <c>[host]:port</c> when <paramref name="host"/> is an IPv6 address written without brackets.</returns>
	/// <remarks>The spelling is the one the host-key pins of the SSH package use for their <c>host:port</c> entries; the two are kept apart on purpose, so the core names no wire protocol, and both are pinned by tests.</remarks>
	private static string EndpointOf(string host, int port)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		bool bareIpv6 = host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('[');
		return bareIpv6 ? $"[{host}]:{port}" : $"{host}:{port}";
	}

	/// <summary>Checks and trims the device key of a target.</summary>
	/// <param name="deviceKey">The key as the caller gave it.</param>
	/// <returns>The trimmed key, or <see langword="null"/> when the caller gave none.</returns>
	/// <exception cref="ArgumentException">The key is blank or longer than <see cref="MAX_KEY_LENGTH"/> characters; the message does not quote it.</exception>
	internal static string? Normalize(string? deviceKey)
	{
		if (deviceKey is null)
		{
			return null;
		}

		string trimmed = deviceKey.Trim();
		if (trimmed.Length == 0)
		{
			throw new ArgumentException("DeviceTarget.DeviceKey must not be blank when it is set.", nameof(deviceKey));
		}

		if (trimmed.Length > MAX_KEY_LENGTH)
		{
			throw new ArgumentException($"DeviceTarget.DeviceKey must be at most {MAX_KEY_LENGTH} characters.", nameof(deviceKey));
		}

		return trimmed;
	}
}
