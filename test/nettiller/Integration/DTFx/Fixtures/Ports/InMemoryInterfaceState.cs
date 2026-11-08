// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// What a <c>no shutdown</c> does to a fault the port had (a missing carrier, an err-disabled state): the link-behaviour policy of <see cref="InMemoryInterfaceState"/>.
/// </summary>
internal enum NoShutdownEffect
{
	/// <summary>Bringing the port up renegotiates the link: the fault is gone and the port comes up. This is the situation a bounce is for.</summary>
	ClearsFault = 0,

	/// <summary>The fault outlives the bounce: the port is administratively up and stays operationally down.</summary>
	KeepsFault = 1,
}

/// <summary>
/// The interface state of a simulated device, in memory: a lock-guarded table that every SSH connection of the device shares (each step of the orchestration opens a new
/// session on a new script, and what the first one changed is what the next one reads).
/// </summary>
/// <remarks>
/// <para>
/// Per port: a Linux name, whether it exists, its administrative state, a carrier fault, and an err-disabled flag (in memory only, the kernel has no equivalent). A port is
/// operationally up when it is administratively up, has no fault, is not err-disabled, and its peer, if it has one (<see cref="Link"/>), is administratively up too: downing one
/// end of a link clears the carrier of the other, like a veth pair.
/// </para>
/// <para>
/// The link-behaviour policy (<see cref="NoShutdown"/>) decides what bringing a port up does to a fault. A test drives a flap or a recovery that happens on its own by calling
/// <see cref="SetCarrier"/> from the test thread on a history event; nothing here counts reads.
/// </para>
/// </remarks>
internal sealed class InMemoryInterfaceState : IInterfaceState
{
	private readonly Lock _sync = new();

	private readonly Dictionary<string, Port> _ports = new(StringComparer.Ordinal);

	private readonly List<string> _adminChanges = [];

	private NoShutdownEffect _noShutdown;

	/// <summary>Gets or sets what a <c>no shutdown</c> does to a fault the port had.</summary>
	public NoShutdownEffect NoShutdown
	{
		get { lock (_sync) { return _noShutdown; } }
		set { lock (_sync) { _noShutdown = value; } }
	}

	/// <summary>
	/// Gets every change of an administrative state that the table made, in order, as <c>eth1 down</c> / <c>eth1 up</c>. A change that was staged and never
	/// committed, or refused, is not in it, and neither is a line that sets the state the port is already in: it is what the table really did.
	/// </summary>
	public IReadOnlyList<string> AdminChanges
	{
		get { lock (_sync) { return [.. _adminChanges]; } }
	}

	/// <summary>Adds a port that exists and has a carrier. Seeding a port is not a change of its administrative state: <see cref="AdminChanges"/> does not list it.</summary>
	/// <param name="linuxName">The Linux name of the port.</param>
	/// <param name="adminUp">Whether the port starts administratively up.</param>
	/// <returns>This state, for chaining.</returns>
	public InMemoryInterfaceState AddPort(string linuxName, bool adminUp = true)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(linuxName);

		lock (_sync)
		{
			_ports[linuxName] = new Port { AdminUp = adminUp };
		}

		return this;
	}

	/// <summary>Joins two ports with a link: while either is administratively down, the other has no carrier.</summary>
	/// <param name="first">The Linux name of one end.</param>
	/// <param name="second">The Linux name of the other end.</param>
	/// <returns>This state, for chaining.</returns>
	public InMemoryInterfaceState Link(string first, string second)
	{
		lock (_sync)
		{
			Port a = Require(first);
			Port b = Require(second);
			a.Peer = second;
			b.Peer = first;
		}

		return this;
	}

	/// <summary>Marks a port err-disabled, or clears the mark.</summary>
	/// <param name="linuxName">The Linux name of the port.</param>
	/// <param name="errDisabled">Whether the platform shut the port down for a violation.</param>
	public void SetErrDisabled(string linuxName, bool errDisabled)
	{
		lock (_sync)
		{
			Require(linuxName).ErrDisabled = errDisabled;
		}
	}

	/// <inheritdoc/>
	public InterfaceStatus Read(string linuxName)
	{
		ArgumentNullException.ThrowIfNull(linuxName);

		lock (_sync)
		{
			return _ports.TryGetValue(linuxName, out Port? port)
				? new InterfaceStatus(Exists: true, port.AdminUp, LowerUp(port), port.ErrDisabled)
				: InterfaceStatus.Missing;
		}
	}

	/// <inheritdoc/>
	public void SetAdmin(string linuxName, bool adminUp)
	{
		ArgumentNullException.ThrowIfNull(linuxName);

		lock (_sync)
		{
			Port port = Require(linuxName);
			bool wasUp = port.AdminUp;
			port.AdminUp = adminUp;
			if (adminUp && !wasUp && _noShutdown == NoShutdownEffect.ClearsFault)
			{
				port.CarrierFault = false;
				port.ErrDisabled = false;
			}

			if (wasUp != adminUp)
			{
				_adminChanges.Add(string.Create(CultureInfo.InvariantCulture, $"{linuxName} {(adminUp ? "up" : "down")}"));
			}
		}
	}

	/// <inheritdoc/>
	public void SetCarrier(string linuxName, bool present)
	{
		ArgumentNullException.ThrowIfNull(linuxName);

		lock (_sync)
		{
			Require(linuxName).CarrierFault = !present;
		}
	}

	private bool LowerUp(Port port)
	{
		bool peerUp = port.Peer is null || (_ports.TryGetValue(port.Peer, out Port? peer) && peer.AdminUp);
		return port.AdminUp && !port.CarrierFault && !port.ErrDisabled && peerUp;
	}

	private Port Require(string linuxName) =>
		_ports.TryGetValue(linuxName, out Port? port) ? port : throw new InvalidOperationException($"The simulated device has no port {linuxName}.");

	private sealed class Port
	{
		public bool AdminUp { get; set; }

		public bool CarrierFault { get; set; }

		public bool ErrDisabled { get; set; }

		public string? Peer { get; set; }
	}
}
