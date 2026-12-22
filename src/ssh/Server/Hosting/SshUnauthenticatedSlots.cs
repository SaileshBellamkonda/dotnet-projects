// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The places for connections that have not authenticated: a number in all, and a number for one source. A connection
/// with no address counts for the first alone.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 9.3.5.
/// </para>
/// </remarks>
internal sealed class SshUnauthenticatedSlots(SshServerDefenceOptions options)
{
	private readonly Lock _gate = new();
	private readonly Dictionary<IPAddress, int> _sources = [];
	private int _taken;

	/// <summary>Takes a place, which disposing gives back.</summary>
	public bool TryTake(EndPoint? remoteEndPoint, [NotNullWhen(true)] out IDisposable? slot)
	{
		IPAddress? source = SourceOf(remoteEndPoint, options.IPv6SourcePrefixLength);

		lock (_gate)
		{
			int ofSource = source is null ? 0 : _sources.GetValueOrDefault(source);

			if (_taken >= options.MaximumUnauthenticatedConnections
				|| (source is not null && ofSource >= options.MaximumUnauthenticatedPerSource))
			{
				slot = null;

				return false;
			}

			_taken++;

			if (source is not null)
			{
				_sources[source] = ofSource + 1;
			}
		}

		slot = new Slot(this, source);

		return true;
	}

	/// <summary>Gets what counts as one source: an IPv4 address, or the network of an IPv6 address.</summary>
	private static IPAddress? SourceOf(EndPoint? remoteEndPoint, int prefixLength)
	{
		if (remoteEndPoint is not IPEndPoint { Address: IPAddress address })
		{
			return null;
		}

		if (address.IsIPv4MappedToIPv6)
		{
			return address.MapToIPv4();
		}

		if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
		{
			return address;
		}

		byte[] bytes = address.GetAddressBytes();

		for (int i = 0; i < bytes.Length; i++)
		{
			int kept = Math.Clamp(prefixLength - (i * 8), 0, 8);
			bytes[i] &= (byte)(0xff00 >> kept);
		}

		return new IPAddress(bytes);
	}

	private void Release(IPAddress? source)
	{
		lock (_gate)
		{
			_taken--;

			if (source is null)
			{
				return;
			}

			if (_sources[source] == 1)
			{
				_ = _sources.Remove(source);
			}
			else
			{
				_sources[source]--;
			}
		}
	}

	private sealed class Slot(SshUnauthenticatedSlots owner, IPAddress? source) : IDisposable
	{
		private int _released;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				owner.Release(source);
			}
		}
	}
}
