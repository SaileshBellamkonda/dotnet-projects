// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Rewrites or drops text of a peer before the libraries log it.
/// </summary>
/// <remarks>
/// <para>
/// Every registered filter is asked, in the order of registration, each with what the one before it returned. The record
/// is written all the same, with its event id and reason code; only the text changes. What a filter returns is cut and
/// escaped as unfiltered text is, so a filter cannot put control characters into a log.
/// </para>
/// <para>
/// A filter that throws drops the text: the connection goes on and the unfiltered text is not logged. Calls can come
/// from several connections at once, and on the flow that reads a connection, so a filter must be thread-safe and quick.
/// </para>
/// <para>
/// Only logs are filtered. Exceptions, events and handlers that give text of the peer to the caller give it as before.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPeerTextFilter
{
	/// <summary>Gives what may be logged of a text of the peer.</summary>
	/// <param name="kind">What the text is.</param>
	/// <param name="text">The text, not escaped and not cut.</param>
	/// <returns>The text to log, or <see langword="null"/> to log none of it.</returns>
	string? Filter(SshPeerTextKind kind, string text);
}
