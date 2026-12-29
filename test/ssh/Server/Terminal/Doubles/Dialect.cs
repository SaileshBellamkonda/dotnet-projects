// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Terminal.Doubles;

/// <summary>
/// The command lines of one system. A marker is text the output holds and the command line itself does not, so that the
/// echo of a terminal cannot satisfy a test.
/// </summary>
internal sealed record Dialect
{
	public required string ShellPath { get; init; }

	public required string MissingShellPath { get; init; }

	public required string LineEnd { get; init; }

	public required Func<uint, string> Exit { get; init; }

	public required Func<int, int, string> SizePattern { get; init; }

	/// <summary>Gets shell input that shows the program sees a terminal, ending with a line end.</summary>
	public required string TerminalCheck { get; init; }

	public required string TerminalCheckMarker { get; init; }

	/// <summary>Gets a command that writes out-2 to output and err-4 to errors, and ends with status 3.</summary>
	public required string TwoStreams { get; init; }

	public required string TypeAndSize { get; init; }

	public required string ShowSize { get; init; }

	public required string ReadyMarker { get; init; }

	public required string WaitsForAttention { get; init; }

	public required string AttentionMarker { get; init; }

	public required string ShowAccount { get; init; }

	public required string ShowEnvironment { get; init; }

	/// <summary>Gets a command that starts a child, writes pid= and its identifier, and waits for it.</summary>
	public required string StartsAChildAndWaits { get; init; }

	/// <summary>Gets shell input that starts a background child and writes pid= and its identifier.</summary>
	public required string LeavesAChild { get; init; }

	public required string ShowShellProcessId { get; init; }

	/// <summary>Gets a command that writes pid= and its identifier to errors, then output without end.</summary>
	public required string WritesForever { get; init; }

	public required string ReadsNothing { get; init; }

	public required string WritesEveryByte { get; init; }

	/// <summary>Gets a command that writes the prompt marker, reads a line without echo and writes done-2.</summary>
	public required string AsksForAPassword { get; init; }

	public required string PromptMarker { get; init; }
}
