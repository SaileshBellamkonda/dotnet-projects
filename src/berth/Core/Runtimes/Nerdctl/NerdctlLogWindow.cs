#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Corrects the output of <c>nerdctl logs</c> where it differs from that of docker.
/// </summary>
/// <remarks>
/// <para>
/// <c>nerdctl</c> drops the fractions of a second of <c>--since</c> and <c>--until</c>, and so would repeat the end of an
/// earlier run of a container. It also records each piece of a line that a container writes in pieces on its own, and with
/// <c>--timestamps</c> puts a timestamp in front of every one.
/// </para>
/// <para>
/// A timestamp inside a line is taken for one of those when it is in the form of <c>nerdctl</c> and not earlier than the
/// one the line starts with. A time the container wrote itself is earlier, since it was written before it was recorded.
/// </para>
/// </remarks>
internal sealed partial class NerdctlLogWindow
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
	/// Prepares the arguments of a <c>logs</c> command that shows timestamps or whose times have fractions.
	/// </summary>
	/// <param name="arguments">The arguments, which are changed to ask for whole seconds and for timestamps.</param>
	/// <returns>The corrections to apply to the output, or <see langword="null" /> when the command needs none.</returns>
	public static NerdctlLogWindow? Prepare(List<string> arguments)
	{
		decimal? since = Take(arguments, "--since", Math.Floor);
		decimal? until = Take(arguments, "--until", Math.Ceiling);
		bool keepTimestamps = arguments.Contains("--timestamps");

		if (since is null && until is null && !keepTimestamps)
		{
			return null;
		}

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
	/// <returns>The line to write, or <see langword="null" /> when it is outside the times asked for.</returns>
	public ReadOnlyMemory<byte>? Filter(ReadOnlyMemory<byte> line)
	{
		// Latin-1 keeps every byte as it is, whatever the container wrote.
		string text = Encoding.Latin1.GetString(line.Span);
		Match start = Timestamp().Match(text);

		// A message of the command itself carries no timestamp.
		if (!start.Success || start.Index != 0)
		{
			return line;
		}

		decimal time = Seconds(start);

		if (time < _since || time > _until)
		{
			return null;
		}

		string content = Timestamp().Replace(text[start.Length..], inside => Seconds(inside) >= time ? string.Empty : inside.Value);

		return Encoding.Latin1.GetBytes(_keepTimestamps ? start.Value + content : content);
	}

	private static decimal Seconds(Match timestamp)
		=> (DateTimeOffset.Parse(timestamp.ValueSpan.TrimEnd(), CultureInfo.InvariantCulture) - DateTimeOffset.UnixEpoch).Ticks / (decimal)TimeSpan.TicksPerSecond;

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

	[GeneratedRegex("""\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d{1,9})?Z """)]
	private static partial Regex Timestamp();
}
