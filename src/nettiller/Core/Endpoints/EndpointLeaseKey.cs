// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the lease group names are experimental; NetTiller.Core composes keys with them

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The pool that an endpoint lease counts in, and the lease key and capacity of that pool. A lease key is opaque text to a lease store, so composing it needs nothing new from a store.
/// </summary>
/// <remarks>
/// <para>
/// The session pool is keyed by the identity of the device, as the command-line lease is, and every other pool by the identity, <c>#</c> and the group. A group has the shape of a protocol key, so it holds no <c>#</c>; a
/// <see cref="DeviceTarget.DeviceKey"/> that holds one can meet only the key of a group that the operator named.
/// </para>
/// </remarks>
internal static class EndpointLeaseKey
{
	private const char SEPARATOR = '#';

	private const int PREFIX_LENGTH = 440;

	/// <summary>Chooses the group of a request.</summary>
	/// <param name="poolGroup">The group that the request names, or <see langword="null"/>.</param>
	/// <param name="descriptor">The protocol of the endpoint.</param>
	/// <returns>The group of the request, else the one of the descriptor, else the key of the protocol.</returns>
	internal static string GroupOf(string? poolGroup, DeviceEndpointDescriptor descriptor) => poolGroup ?? descriptor.LeaseGroup ?? descriptor.Key;

	/// <summary>Composes the lease key of a pool.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="group">The group of the pool.</param>
	/// <returns>The key. One that would be longer than a lease accepts keeps its first 440 characters, followed by <c>~</c> and the SHA-256 of the whole key in base64url, so it is at most 484 characters.</returns>
	internal static string Compose(string identity, string group)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(identity);
		ArgumentException.ThrowIfNullOrWhiteSpace(group);

		string key = string.Equals(group, EndpointLeaseGroups.Session, StringComparison.Ordinal) ? identity : $"{identity}{SEPARATOR}{group}";
		if (key.Length <= DeviceIdentity.MAX_KEY_LENGTH)
		{
			return key;
		}

		// Half of a character of two code units is not text, and a store of text could not keep it.
		int length = char.IsHighSurrogate(key[PREFIX_LENGTH - 1]) ? PREFIX_LENGTH - 1 : PREFIX_LENGTH;
		return $"{key.AsSpan(0, length)}~{Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}";
	}

	/// <summary>Chooses the capacity of a pool.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="pools">The endpoint options of the credential domain.</param>
	/// <param name="descriptor">The protocol of the endpoint.</param>
	/// <param name="group">The group of the pool.</param>
	/// <returns>The session cap for the session pool, else the capacity that the options set for the group, else the one they set for the protocol, else the one of the descriptor.</returns>
	internal static int CapacityOf(NetTillerOptions options, EndpointPoolOptions pools, DeviceEndpointDescriptor descriptor, string group)
	{
		if (string.Equals(group, EndpointLeaseGroups.Session, StringComparison.Ordinal))
		{
			return options.MaxConcurrentSessionsPerDevice;
		}

		return pools.Capacity.TryGetValue(group, out int capacity) || pools.Capacity.TryGetValue(descriptor.Key, out capacity) ? capacity : descriptor.DefaultCapacity;
	}
}
