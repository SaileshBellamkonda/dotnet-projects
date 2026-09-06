// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What became of the configuration mode when the engine cleaned up after a rejected line.
/// </summary>
public enum RejectionCleanup
{
	/// <summary>The engine did not leave the configuration mode: the send stays in it on purpose, or the platform needs no cleanup.</summary>
	NotAttempted = 0,

	/// <summary>The engine left the configuration mode.</summary>
	Left = 1,

	/// <summary>Leaving the configuration mode failed, so the state of the device is not known.</summary>
	Failed = 2,
}

/// <summary>
/// A configuration send that stopped at a rejected line, after the engine cleaned up: what a driver needs to say how many of the leading lines the device still holds.
/// </summary>
/// <param name="Commands">The lines of the send.</param>
/// <param name="Index">The zero-based index of the rejected line.</param>
/// <param name="DiscardConfirmed">Whether the engine discarded the candidate and confirmed that it reads as clean.</param>
/// <param name="DiscardFailed">Whether an attempt to discard the candidate was cut off, so its outcome is not known.</param>
/// <param name="Cleanup">What became of the configuration mode.</param>
public sealed record RejectedSend(IReadOnlyList<string> Commands, int Index, bool DiscardConfirmed, bool DiscardFailed, RejectionCleanup Cleanup)
{
	/// <summary>Gets the prompt the session showed when the first line of the send was about to be written.</summary>
	/// <value>
	/// The prompt text, trimmed; it is device text. Empty when the engine did not record it (a platform that never reads one, or a send that did not get that far), which a driver treats as not known. A platform whose
	/// prompt shows where the session is (a block of its own) reads from it whether the send began inside something an earlier send had left open.
	/// </value>
	public string StartPrompt { get; init; } = string.Empty;

	/// <summary>Gets whether the line at <see cref="Index"/> was written to the device.</summary>
	/// <value>
	/// <see langword="true"/> (the default) for a line that the device rejected, which was written before the device answered. <see langword="false"/> for a line that was refused before it was written (by the write gate): it committed
	/// nothing, however it reads, so only the lines before it count for <see cref="CommitLineSent"/>.
	/// </value>
	public bool RejectedLineWritten { get; init; } = true;

	/// <summary>Gets whether a commit command was written by the lines up to and including the rejected one.</summary>
	/// <value>
	/// <see langword="true"/> when one of those lines is a commit command (<see cref="DeviceDriver.IsCommitLine"/>); a rejected commit may still have taken effect. The line at <see cref="Index"/> is one of them only while
	/// <see cref="RejectedLineWritten"/> is <see langword="true"/>.
	/// </value>
	public bool CommitLineSent
	{
		get
		{
			int last = RejectedLineWritten ? Index : Index - 1;
			for (int index = 0; index <= last && index < Commands.Count; index++)
			{
				if (Commands[index] is { } line && DeviceDriver.IsCommitLine(line))
				{
					return true;
				}
			}

			return false;
		}
	}
}
