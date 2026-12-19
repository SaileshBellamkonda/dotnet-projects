// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Remembers the identities under which hosts are leased without a device key, and warns once about a host that has two at the same time.
/// </summary>
/// <remarks>
/// <para>
/// The identity of a device is its host and port unless the caller sets <see cref="DeviceTarget.DeviceKey"/>, so a router that answers two protocols on two ports counts as two devices. The memory is bounded: when it is full, further
/// identities are not remembered and further hosts are not warned about.
/// </para>
/// </remarks>
/// <param name="capacity">The most identities that are remembered at once, and the most hosts that are warned about.</param>
internal sealed class EndpointIdentityTracker(int capacity = EndpointIdentityTracker.DEFAULT_CAPACITY)
{
	internal const int DEFAULT_CAPACITY = 1024;

	private readonly Lock _state = new();

	// By host, the identities that are open and the number of leases of each.
	private readonly Dictionary<string, Dictionary<string, int>> _open = new(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the memory of the process, which the openers of every credential domain share.</summary>
	internal static EndpointIdentityTracker Shared { get; } = new();

	/// <summary>Gets the number of identities that are remembered.</summary>
	internal int Count
	{
		get
		{
			lock (_state)
			{
				return _open.Values.Sum(static identities => identities.Count);
			}
		}
	}

	/// <summary>Remembers one lease of a device without a key, and warns when its host is already leased under another identity.</summary>
	/// <param name="host">The host that is connected to.</param>
	/// <param name="identity">The identity of the lease.</param>
	/// <param name="logger">The logger of the warning, or <see langword="null"/> for none, which leaves the host to be warned about later.</param>
	/// <returns>The action that forgets the lease, to be run once when it ends.</returns>
	internal Action Open(string host, string identity, ILogger? logger)
	{
		bool warn = false;
		bool remembered = false;
		lock (_state)
		{
			_ = _open.TryGetValue(host, out Dictionary<string, int>? identities);
			bool other = identities is not null && identities.Keys.Any(known => !string.Equals(known, identity, StringComparison.OrdinalIgnoreCase));
			if (other && logger is not null && _warned.Count < capacity)
			{
				warn = _warned.Add(host);
			}

			if (identities is not null && identities.TryGetValue(identity, out int leases))
			{
				identities[identity] = leases + 1;
				remembered = true;
			}
			else if (_open.Values.Sum(static known => known.Count) < capacity)
			{
				identities ??= _open[host] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
				identities[identity] = 1;
				remembered = true;
			}
		}

		if (warn)
		{
			NetTillerLog.DeviceUnderTwoIdentities(logger!, host);
		}

		return remembered ? () => Close(host, identity) : static () => { };
	}

	private void Close(string host, string identity)
	{
		lock (_state)
		{
			Dictionary<string, int> identities = _open[host];
			if (--identities[identity] == 0)
			{
				_ = identities.Remove(identity);
				if (identities.Count == 0)
				{
					_ = _open.Remove(host);
				}
			}
		}
	}
}
