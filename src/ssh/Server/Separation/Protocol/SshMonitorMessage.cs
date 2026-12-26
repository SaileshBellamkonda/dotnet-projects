// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>A group of fields of the monitor protocol.</summary>
internal abstract class SshMonitorPart
{
	/// <summary>Writes or reads the fields in their order on the wire.</summary>
	/// <param name="wire">What writes or reads.</param>
	public abstract void Serialize(SshMonitorWire wire);
}

/// <summary>One message between the monitor and the network process of a connection.</summary>
/// <remarks>
/// <para>
/// No request after login carries a user name: the account is the one the monitor holds.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal abstract class SshMonitorMessage : SshMonitorPart
{
	/// <summary>Gets the type on the wire.</summary>
	public abstract SshMonitorMessageType Type { get; }

	/// <summary>Gets or sets the number that joins a reply to its request; zero when there is none.</summary>
	public uint Correlation { get; set; }

	/// <summary>Overwrites what the message holds in secret.</summary>
	public virtual void Erase()
	{
	}
}

/// <summary>A message with no fields.</summary>
internal abstract class SshMonitorSignal : SshMonitorMessage
{
	public sealed override void Serialize(SshMonitorWire wire)
	{
	}
}
