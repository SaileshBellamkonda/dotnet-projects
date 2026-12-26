#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Applies <c>--since</c> and <c>--until</c> to the lines of <c>nerdctl logs</c>, which drops their fractions of a second
/// and so would repeat the end of an earlier run of a container.
/// </summary>
internal sealed class NerdctlLogWindow
{
	private readonly decimal? _since;

	private readonly decimal? _until;

	private readonly bool _keepTimestamps;

	private NerdctlLogWindow(decimal? since, decimal? until, bool keepTimestamps)
	{
		_since = since;
		_until = until;
		_keepTimestamps = keepTimestamps;
	}

	/// <summary>
	/// Prepares the arguments of a <c>logs</c> command whose times have fractions.
	/// </summary>
	/// <param name="arguments">The arguments, which are changed to ask for whole seconds and for timestamps.</param>
	/// <returns>The window to apply to the output, or <see langword="null" /> when the command needs none.</returns>
	public static NerdctlLogWindow? Prepare(List<string> arguments)
	{
		decimal? since = Take(arguments, "--since", Math.Floor);
		decimal? until = Take(arguments, "--until", Math.Ceiling);

		if (since is null && until is null)
		{
			return null;
		}

		bool keepTimestamps = arguments.Contains("--timestamps");

		if (!keepTimestamps)
		{
			arguments.Insert(1, "--timestamps");
		}

		return new NerdctlLogWindow(since, until, keepTimestamps);
	}

	/// <summary>
	/// Filters one line of the output.
	/// </summary>
	/// <param name="line">The line, which starts with its timestamp.</param>
	/// <returns>The line to write, or <see langword="null" /> when it is outside the window.</returns>
	public ReadOnlyMemory<byte>? Filter(ReadOnlyMemory<byte> line)
	{
		int space = line.Span.IndexOf((byte)' ');

		// A message of the command itself carries no timestamp.
		if (space < 0 || !DateTimeOffset.TryParse(Encoding.ASCII.GetString(line.Span[..space]), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset written))
		{
			return line;
		}

		decimal time = (written - DateTimeOffset.UnixEpoch).Ticks / (decimal)TimeSpan.TicksPerSecond;

		if (time < _since || time > _until)
		{
			return null;
		}

		return _keepTimestamps ? line : line[(space + 1)..];
	}

	// Only a time with a fraction needs the window.
	private static decimal? Take(List<string> arguments, string option, Func<decimal, decimal> round)
	{
		int index = arguments.IndexOf(option);

		if (index < 0 || !arguments[index + 1].Contains('.', StringComparison.Ordinal))
		{
			return null;
		}

		decimal time = decimal.Parse(arguments[index + 1], CultureInfo.InvariantCulture);
		arguments[index + 1] = round(time).ToString(CultureInfo.InvariantCulture);
		return time;
	}
}
