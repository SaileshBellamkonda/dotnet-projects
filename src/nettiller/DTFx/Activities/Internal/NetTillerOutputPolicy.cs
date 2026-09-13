// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Applies the length caps that keep results small enough for the DTFx orchestration history.
/// </summary>
internal static class NetTillerOutputPolicy
{
	// Every character a single-line diagnostic message must not carry: the C0 controls (NUL, BEL, ESC, tab, CR, LF, and the rest), DEL and the C1 controls
	// (0x7F to 0x9F, which include the one-character forms of CSI, OSC and NEL), and the Unicode line and paragraph separators, which end a line in a log viewer.
	private static readonly SearchValues<char> _controlCharacters = SearchValues.Create(
		[.. Enumerable.Range(0, 0x20).Select(static code => (char)code), .. Enumerable.Range(0x7f, 0x21).Select(static code => (char)code), '\u2028', '\u2029']);

	/// <summary>
	/// Truncates text to a maximum length without splitting a surrogate pair.
	/// </summary>
	/// <param name="value">The text to cap, or <see langword="null"/>.</param>
	/// <param name="maxLength">The maximum length in characters. A value less than 1 yields an empty result.</param>
	/// <returns>The possibly truncated text and whether truncation occurred; <see langword="null"/> and <see langword="false"/> for a <see langword="null"/> input.</returns>
	public static (string? Value, bool Truncated) Cap(string? value, int maxLength)
	{
		if (value is null)
		{
			return (null, false);
		}

		if (maxLength < 1)
		{
			return (string.Empty, value.Length > 0);
		}

		if (value.Length <= maxLength)
		{
			return (value, false);
		}

		int length = maxLength;
		if (char.IsHighSurrogate(value[length - 1]))
		{
			length--;
		}

		return (value[..length], true);
	}

	/// <summary>
	/// Fits the output of a command into what is left of a batch's output budget.
	/// </summary>
	/// <param name="result">The command result, whose output is already capped to the per-command maximum.</param>
	/// <param name="remaining">The characters still available to the batch; updated by the call.</param>
	/// <returns>
	/// <paramref name="result"/> when its output is absent, empty, or fits; a copy cut off at the budget when it crosses it; a copy with an
	/// empty output when the budget is already spent. A copy has <see cref="DeviceCommandResultV2.OutputTruncated"/> set.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <see langword="null"/>.</exception>
	/// <remarks>Only the returned output changes: the status, error, parsed records, prompt, and duration are kept.</remarks>
	public static DeviceCommandResultV2 FitBatchBudget(DeviceCommandResultV2 result, ref int remaining)
	{
		ArgumentNullException.ThrowIfNull(result);

		if (string.IsNullOrEmpty(result.Output))
		{
			return result;
		}

		if (remaining <= 0)
		{
			return result with { Output = string.Empty, OutputTruncated = true };
		}

		if (result.Output.Length <= remaining)
		{
			remaining -= result.Output.Length;
			return result;
		}

		(string? capped, _) = Cap(result.Output, remaining);
		remaining = 0;
		return result with { Output = capped, OutputTruncated = true };
	}

	/// <summary>
	/// Neutralizes the control characters of a diagnostic message, so that it is one line of printable text, and bounds it.
	/// </summary>
	/// <param name="value">The message, or <see langword="null"/>.</param>
	/// <param name="maxLength">The maximum length in characters.</param>
	/// <returns>
	/// The message on one line, ending in an ellipsis when it was shortened; an empty string for a <see langword="null"/> input. Every C0 control character
	/// (including NUL, BEL, ESC, tab, CR and LF), DEL, every C1 control character, and the Unicode line and paragraph separators is replaced by a space (a
	/// CR LF pair by one space), so text that came from a device cannot carry an escape or OSC sequence, a bell, or a line break into a failure reason or a
	/// log. The rest of the text is unchanged, and the replacement never makes it longer.
	/// </returns>
	public static string Bound(string? value, int maxLength)
	{
		if (string.IsNullOrEmpty(value))
		{
			return string.Empty;
		}

		string oneLine = NeutralizeControlCharacters(value);
		if (oneLine.Length <= maxLength)
		{
			return oneLine;
		}

		(string? capped, _) = Cap(oneLine, Math.Max(1, maxLength - 3));
		return capped + "...";
	}

	private static string NeutralizeControlCharacters(string value)
	{
		if (!value.AsSpan().ContainsAny(_controlCharacters))
		{
			return value;
		}

		StringBuilder builder = new(value.Length);
		for (int index = 0; index < value.Length; index++)
		{
			char current = value[index];
			if (!_controlCharacters.Contains(current))
			{
				builder.Append(current);
				continue;
			}

			builder.Append(' ');

			// A CR LF pair is one line break, so it becomes one space.
			if (current == '\r' && index + 1 < value.Length && value[index + 1] == '\n')
			{
				index++;
			}
		}

		return builder.ToString();
	}
}
