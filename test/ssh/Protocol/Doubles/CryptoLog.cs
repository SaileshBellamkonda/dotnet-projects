// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>What the toy algorithms were asked to do.</summary>
internal sealed class CryptoLog
{
	/// <summary>Gets the packets protected or checked: who, which way, its number and its message number.</summary>
	public ConcurrentQueue<(string Algorithm, bool Outbound, uint SequenceNumber, byte Message)> Packets { get; } = new();

	/// <summary>Gets the keys and IVs a cipher was made with.</summary>
	public ConcurrentQueue<(string Algorithm, bool Outbound, string KeyAndIv)> Keys { get; } = new();

	/// <summary>Gets the cipher instances that were disposed: who and which way.</summary>
	public ConcurrentQueue<(string Algorithm, bool Outbound)> Disposed { get; } = new();

	/// <summary>Gets the compression contexts made.</summary>
	public ConcurrentQueue<(string Algorithm, bool Outbound)> Compressions { get; } = new();
}
