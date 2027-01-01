// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Keeps a connection from ending as idle, as while a decision about a channel or a request is pending.</summary>
/// <remarks>
/// <para>
/// Disposing ends the hold; disposing again does nothing. A hold is no activity: where the idle limit passed while it
/// lasted, the connection ends as idle soon after, unless <see cref="Allow"/> was called. No hold keeps a connection
/// without activity beyond the idle limit plus the time it was given for.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshIdleHold : IDisposable
{
	/// <summary>
	/// Says that what was pending is allowed, so that the idle limit starts again when the hold ends, within the bound of
	/// the holds.
	/// </summary>
	void Allow();
}
