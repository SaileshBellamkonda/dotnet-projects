// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A read that a driver hook asks the <see cref="DriverContext"/> to perform: the patterns to wait for, with an optional time budget and settle time.
/// </summary>
/// <remarks>
/// <para>
/// This is the part of the engine's read request that a hook may choose. The size limit, the prompt assembly, and the mode of the read stay with the engine, which turns this request into
/// its own specification. A request ends as soon as one pattern matches. <see cref="EndsAtPrompt"/> adds the platform's own prompt pattern (<see cref="PromptSpec.Pattern"/> and the
/// terminators) as a <see cref="ReadPatternRole.Prompt"/> pattern after the listed ones, so a hook that waits for a question or for the prompt, whichever comes first, lists the question and
/// sets the flag.
/// </para>
/// <para>
/// The time budget is absolute and is measured with the context's <see cref="DriverContext.TimeProvider"/>. A read that runs out of time throws a <see cref="DeviceReadTimeoutException"/>
/// unless <see cref="ThrowOnTimeout"/> is off, in which case it returns with <see cref="DriverReadResult.TimedOut"/> set.
/// </para>
/// </remarks>
public sealed record DriverRead
{
	/// <summary>Gets the patterns to wait for, in priority order.</summary>
	/// <value>An empty list by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<ReadPattern> Patterns { get; init => field = value is null ? [] : [.. value]; } = [];

	/// <summary>Gets whether the platform's prompt also ends the read.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool EndsAtPrompt { get; init; }

	/// <summary>Gets the time the read may take in total.</summary>
	/// <value>A positive duration, or <see langword="null"/> (the default) for the read timeout of the session.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets how long the channel must stay silent after a match before the read returns.</summary>
	/// <value>
	/// A non-negative duration, or <see langword="null"/> (the default) for the engine's default: no settle time for a command, 200 ms for a mode check or a setup step. A pattern that names its own
	/// (<see cref="ReadPattern.Settle"/>) uses that one after it matched.
	/// </value>
	public TimeSpan? Settle { get; init; }

	/// <summary>Gets whether a read that runs out of time throws.</summary>
	/// <value><see langword="true"/> by default. When <see langword="false"/> the read returns with <see cref="DriverReadResult.TimedOut"/> set and the text collected so far.</value>
	public bool ThrowOnTimeout { get; init; } = true;

	/// <summary>Creates a request that ends at the platform's prompt.</summary>
	/// <param name="timeout">The time the read may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>A request with <see cref="EndsAtPrompt"/> set and no other pattern.</returns>
	public static DriverRead ToPrompt(TimeSpan? timeout = null) => new() { EndsAtPrompt = true, Timeout = timeout };

	/// <summary>Creates a request that ends when one expression matches.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <param name="timeout">The time the read may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>A request with one <see cref="ReadPatternRole.Expect"/> pattern.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="pattern"/> is <see langword="null"/>.</exception>
	public static DriverRead ToPattern(string pattern, RegexOptions options = RegexOptions.None, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		return new DriverRead
		{
			Patterns = [new ReadPattern { Pattern = pattern, Options = options, Role = ReadPatternRole.Expect }],
			Timeout = timeout,
		};
	}

	/// <summary>Finds every problem with this request.</summary>
	/// <returns>One short fixed message per problem, naming the member; empty when the request is valid. All problems are reported, not only the first.</returns>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (Timeout is { } timeout && timeout <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(Timeout)}: must be positive.");
		}

		if (Settle is { } settle && settle < TimeSpan.Zero)
		{
			problems.Add($"{nameof(Settle)}: must not be negative.");
		}

		bool endsRead = EndsAtPrompt;
		for (int index = 0; index < Patterns.Count; index++)
		{
			ReadPattern? pattern = Patterns[index];
			if (pattern is null)
			{
				problems.Add($"{nameof(Patterns)}[{index}]: must not be null.");
				continue;
			}

			if (Engine.PatternCheck.Problem(pattern.Pattern, pattern.Options) is { } reason)
			{
				problems.Add($"{nameof(Patterns)}[{index}].{nameof(ReadPattern.Pattern)}: {reason}.");
			}

			if (pattern.Settle is { } own && own < TimeSpan.Zero)
			{
				problems.Add($"{nameof(Patterns)}[{index}].{nameof(ReadPattern.Settle)}: must not be negative.");
			}

			endsRead |= pattern.Role is ReadPatternRole.Prompt or ReadPatternRole.Expect;
		}

		if (!endsRead)
		{
			problems.Add($"{nameof(Patterns)}: needs at least one prompt or expect pattern, or {nameof(EndsAtPrompt)}.");
		}

		return problems;
	}
}
