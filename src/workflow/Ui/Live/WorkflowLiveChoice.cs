// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// How the user wants the screens to be kept up to date: from the events stream, on a timer of a chosen interval, or not
/// at all.
/// </summary>
/// <remarks>
/// <para>
/// The choice is remembered in the user's preferences, for every screen. <see cref="Live"/> uses the stream where the API offers it
/// and the default interval where it does not, or while the stream is down.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed record WorkflowLiveChoice
{
	private const string LIVE_KEY = "live";
	private const string OFF_KEY = "off";

	private static readonly TimeSpan[] _intervals =
	[
		TimeSpan.FromSeconds(1),
		TimeSpan.FromSeconds(2),
		TimeSpan.FromSeconds(5),
		TimeSpan.FromSeconds(10),
		TimeSpan.FromSeconds(30),
	];

	private WorkflowLiveChoice(string key, string label, TimeSpan? interval)
	{
		Key = key;
		Label = label;
		Interval = interval;
	}

	/// <summary>Gets the choice of the events stream, where the API offers it.</summary>
	public static WorkflowLiveChoice Live { get; } = new(LIVE_KEY, "Live", null);

	/// <summary>Gets the choice of no automatic reading.</summary>
	public static WorkflowLiveChoice Off { get; } = new(OFF_KEY, "Off", null);

	/// <summary>Gets the intervals a timer can be chosen with, shortest first.</summary>
	public static IReadOnlyList<TimeSpan> Intervals => _intervals;

	/// <summary>Gets the text that stands for the choice in the user's preferences and in a control's values.</summary>
	/// <value><c>live</c>, <c>off</c>, or the whole seconds followed by <c>s</c>, as in <c>5s</c>.</value>
	public string Key { get; }

	/// <summary>Gets the name of the choice as it is shown.</summary>
	/// <value><c>Live</c>, <c>Off</c>, or the seconds as in <c>5 s</c>.</value>
	public string Label { get; }

	/// <summary>Gets the interval of a timer, or <see langword="null"/> for <see cref="Live"/> and <see cref="Off"/>.</summary>
	public TimeSpan? Interval { get; }

	/// <summary>Gets whether this is <see cref="Live"/>.</summary>
	public bool IsLive => string.Equals(Key, LIVE_KEY, StringComparison.Ordinal);

	/// <summary>Gets whether this is <see cref="Off"/>.</summary>
	public bool IsOff => string.Equals(Key, OFF_KEY, StringComparison.Ordinal);

	/// <summary>Gets the choice of a timer.</summary>
	/// <param name="interval">One of <see cref="Intervals"/>.</param>
	/// <returns>The choice.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is none of <see cref="Intervals"/>.</exception>
	public static WorkflowLiveChoice Every(TimeSpan interval)
	{
		if (!_intervals.Contains(interval))
		{
			throw new ArgumentOutOfRangeException(nameof(interval), interval, "The interval is not one the user can choose.");
		}

		return Create(interval);
	}

	/// <summary>Reads a choice from its <see cref="Key"/>.</summary>
	/// <param name="key">The text, or <see langword="null"/>.</param>
	/// <param name="choice">The choice, when the text is one.</param>
	/// <returns><see langword="true"/> when the text names a choice that can be made; <see langword="false"/> for any other text, such as one that a user edited.</returns>
	public static bool TryParse(string? key, [NotNullWhen(true)] out WorkflowLiveChoice? choice)
	{
		choice = null;

		if (string.Equals(key, LIVE_KEY, StringComparison.Ordinal))
		{
			choice = Live;
		}
		else if (string.Equals(key, OFF_KEY, StringComparison.Ordinal))
		{
			choice = Off;
		}
		else if (key is { Length: > 1 } && key[^1] == 's' && int.TryParse(key.AsSpan(0, key.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds))
		{
			choice = _intervals.Where(interval => (int)interval.TotalSeconds == seconds).Select(Create).FirstOrDefault();
		}

		return choice is not null;
	}

	/// <inheritdoc/>
	public override string ToString() => Label;

	private static WorkflowLiveChoice Create(TimeSpan interval)
	{
		int seconds = (int)interval.TotalSeconds;

		return new WorkflowLiveChoice(
			string.Create(CultureInfo.InvariantCulture, $"{seconds}s"),
			string.Create(CultureInfo.InvariantCulture, $"{seconds} s"),
			interval);
	}
}
