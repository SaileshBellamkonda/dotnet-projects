// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// Owns the fake devices of one harness and the ordered log of every activity call they received.
/// </summary>
internal sealed class FakeFleet
{
	private readonly ConcurrentDictionary<string, FakeDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<FakeCall> _log = [];
	private readonly Lock _gate = new();
	private readonly List<PortProfileRequestV2> _portProfileRequests = [];
	private int _inFlight;
	private int _maxInFlight;

	/// <summary>
	/// Gets the port-state profile data that the fake port profile activity serves for a device type, by device type (ignoring case). A device type that is not here is served from the built-in table of <c>NetTiller.Profiles</c>
	/// (read with <c>GetPortStateProfile</c>), like the real activity does for a registry that holds nothing else; an entry with a <see langword="null"/> value is a platform that has no profile, whatever the built-in platforms say.
	/// </summary>
	/// <value>The served profiles; a plugin platform is a profile added here.</value>
	public ConcurrentDictionary<string, PortProfileV2?> PortProfiles { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets or sets the port profile script (zero-based call index, request); return <see langword="null"/> for the default behavior (<see cref="PortProfiles"/>, then the built-in platforms). The script may
	/// throw (for example a <see cref="NetTillerFailure"/>) to simulate an activity failure. The activity reaches no device, so it is neither recorded in <see cref="Log"/> nor counted by <see cref="Operations"/>.
	/// </summary>
	public Func<int, PortProfileRequestV2, PortProfileResultV2?>? OnPortProfile { get; set; }

	/// <summary>
	/// Gets or sets the key of the keyed hash that the fake worker holds, as the <c>ConfigHashKey</c> option of the real one does. With no key, a configuration read that asks for the keyed hash fails with the
	/// <c>Unsupported</c> code before any device is touched (nothing is logged); with a key, the hash of the read is the HMAC-SHA256 of its text under the key.
	/// </summary>
	/// <value>The key bytes, or <see langword="null"/> (the default) for a worker without one.</value>
	public byte[]? ConfigHashKey { get; set; }

	/// <summary>Gets the number of port profile activity calls, including the ones that failed.</summary>
	public int PortProfileCalls
	{
		get
		{
			lock (_gate)
			{
				return _portProfileRequests.Count;
			}
		}
	}

	/// <summary>Gets the requests of the port profile activity calls, in order.</summary>
	public IReadOnlyList<PortProfileRequestV2> PortProfileRequests
	{
		get
		{
			lock (_gate)
			{
				return [.. _portProfileRequests];
			}
		}
	}

	/// <summary>Records a call of the port profile activity.</summary>
	/// <param name="request">The request.</param>
	/// <returns>The zero-based index among the calls of the activity.</returns>
	public int RecordPortProfile(PortProfileRequestV2 request)
	{
		lock (_gate)
		{
			_portProfileRequests.Add(request);
			return _portProfileRequests.Count - 1;
		}
	}

	/// <summary>Gets a device, creating it on first use.</summary>
	/// <param name="host">The device host.</param>
	/// <returns>The device.</returns>
	public FakeDevice Device(string host) => _devices.GetOrAdd(host, static (key, fleet) => new FakeDevice(key, fleet), this);

	/// <summary>Gets a snapshot of the call log in the order the calls started.</summary>
	public IReadOnlyList<FakeCall> Log
	{
		get
		{
			lock (_gate)
			{
				return [.. _log];
			}
		}
	}

	/// <summary>Gets the largest number of activity calls that were running on all devices at once.</summary>
	public int MaxInFlight => Volatile.Read(ref _maxInFlight);

	/// <summary>Counts the calls of an operation on a device.</summary>
	/// <param name="host">The device host.</param>
	/// <param name="operation">The operation name.</param>
	/// <returns>The number of calls.</returns>
	public int Count(string host, string operation)
	{
		lock (_gate)
		{
			return _log.Count(call => string.Equals(call.Host, host, StringComparison.OrdinalIgnoreCase) && call.Operation == operation);
		}
	}

	/// <summary>Gets the operations a device received, in order.</summary>
	/// <param name="host">The device host.</param>
	/// <returns>The operation names.</returns>
	public string[] Operations(string host)
	{
		lock (_gate)
		{
			return [.. _log.Where(call => string.Equals(call.Host, host, StringComparison.OrdinalIgnoreCase)).Select(static call => call.Operation)];
		}
	}

	/// <summary>Records a call.</summary>
	/// <param name="domain">The credential domain.</param>
	/// <param name="host">The device host.</param>
	/// <param name="operation">The operation name.</param>
	/// <returns>The zero-based index among calls of the same operation on the device.</returns>
	public int Record(string domain, string host, string operation)
	{
		lock (_gate)
		{
			int index = _log.Count(call => string.Equals(call.Host, host, StringComparison.OrdinalIgnoreCase) && call.Operation == operation);
			_log.Add(new FakeCall(_log.Count, domain, host, operation));
			return index;
		}
	}

	/// <summary>Tracks the number of calls running at once.</summary>
	/// <param name="delta">+1 when a call starts, -1 when it ends.</param>
	public void ObserveConcurrency(int delta)
	{
		lock (_gate)
		{
			_inFlight += delta;
			_maxInFlight = Math.Max(_maxInFlight, _inFlight);
		}
	}
}

/// <summary>
/// One recorded activity call.
/// </summary>
/// <param name="Sequence">The position in the log.</param>
/// <param name="Domain">The credential domain of the registration that received the call (<c>default</c> or a service key).</param>
/// <param name="Host">The device host.</param>
/// <param name="Operation">The operation: Probe, Command, Batch, Get, Send, or Save.</param>
internal sealed record FakeCall(int Sequence, string Domain, string Host, string Operation);
