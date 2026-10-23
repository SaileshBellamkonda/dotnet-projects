// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FxSsh;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A failure the <see cref="ScriptedSshServer"/> injects into a connection: text of the server's choosing, in a place where a real device sends text of its own (the
/// description of a disconnect message, the error line of an SCP server). Tests choose a marker as the text and prove that it never reaches an exception thrown to the
/// caller or a log entry.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Shared by every project that uses the server through NetTiller.TestKit; the tests that inject faults instantiate it.")]
internal sealed record ScriptedFault
{
	/// <summary>The text the server sends: the description of the disconnect message, or the SCP error line.</summary>
	public required string Text { get; init; }

	/// <summary>The point at which the fault strikes.</summary>
	public ScriptedFaultStage Stage { get; init; } = ScriptedFaultStage.KeyExchange;

	/// <summary>The reason code of the disconnect message (<see cref="ScriptedFaultStage.ScpErrorLine"/> sends none).</summary>
	public DisconnectReason Reason { get; init; } = DisconnectReason.ByApplication;

	/// <summary>
	/// Selects the connections the fault strikes by the position in which the server accepted them (1 is the first connection): a test that needs the shell connection to work and
	/// the SCP connection to fail selects the second one. <see langword="null"/> strikes every connection.
	/// </summary>
	public Func<int, bool>? Connections { get; init; }

	/// <summary>For <see cref="ScriptedFaultStage.ShellLine"/>: the beginning of the line that triggers the fault; <see langword="null"/> for the first line of any kind.</summary>
	public string? LinePrefix { get; init; }

	/// <summary>Returns whether the fault strikes the connection accepted in the given position.</summary>
	/// <param name="connection">The 1-based position of the connection.</param>
	/// <returns><see langword="true"/> when the fault applies.</returns>
	public bool AppliesTo(int connection) => Connections?.Invoke(connection) ?? true;
}
