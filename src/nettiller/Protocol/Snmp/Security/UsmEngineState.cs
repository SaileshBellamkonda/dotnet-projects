// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>What the manager knows of one authoritative engine: its identifier, boots and time (RFC 3414 sections 2.3 and 3.2 step 7b).</summary>
internal sealed class UsmEngineState
{
	/// <summary>Initializes the state of an engine that is not known yet.</summary>
	public UsmEngineState(TimeProvider timeProvider) => throw new NotImplementedException();

	/// <summary>Gets the engine identifier, empty while unknown.</summary>
	public ReadOnlyMemory<byte> EngineId { get; }

	/// <summary>Gets the engine boots.</summary>
	public int Boots { get; }

	/// <summary>Gets the notion of the engine time now.</summary>
	public int Time { get; }

	/// <summary>Takes an engine identifier; a new one starts with boots and time zero.</summary>
	public void Learn(ReadOnlySpan<byte> engineId) => throw new NotImplementedException();

	/// <summary>Applies the time of a message whose code was verified, and tells whether it is inside the window.</summary>
	public bool TryAccept(int boots, int time) => throw new NotImplementedException();
}
