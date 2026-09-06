// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The request the read engine executes: what to wait for, how long, and how much text it may collect.
/// </summary>
/// <remarks>
/// <para>
/// A read is <b>pattern first, then settle</b>: it ends as soon as one of <see cref="Patterns"/> matches, and then watches the channel for <see cref="Settle"/> so that text which follows a
/// prompt the device repaints a moment later is seen too (the last prompt wins). The settle time is zero by default, which ends a read at the first match; the session raises it for the
/// reads where a device is known to repaint (preparation and mode checks use 200 ms). In <see cref="ReadMode.Quiet"/> there is no pattern and the settle time is the quiet period that ends the read.
/// </para>
/// <para>
/// <see cref="Timeout"/> is absolute: it is measured from the start of the read with the session's <see cref="TimeProvider"/> and does not restart when text arrives, so a device that
/// keeps printing cannot extend a read past it. <see cref="MaxLength"/> is counted on arrival; a read that reaches it ends with <see cref="ReadResult.Truncated"/> set, and a verification
/// or guard that depends on the text treats a truncated result as unverifiable.
/// </para>
/// <para>
/// The type is internal: it is the currency between the session, the drivers' <see cref="DriverContext"/>, and the read engine, and it is free to change. Hooks that run in a driver ask
/// for reads with the public <see cref="DriverRead"/>, which the context turns into a spec.
/// </para>
/// </remarks>
internal sealed record ReadSpec
{
	/// <summary>The default for <see cref="MaxLength"/>: the default of <see cref="NetTillerOptions.MaxBufferedOutputLength"/>.</summary>
	internal const int DEFAULT_MAX_LENGTH = NetTillerOptions.DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH;

	/// <summary>Gets how the read decides that it is finished.</summary>
	/// <value><see cref="ReadMode.Pattern"/> by default.</value>
	public ReadMode Mode { get; init; } = ReadMode.Pattern;

	/// <summary>Gets the patterns the read waits for, in priority order.</summary>
	/// <value>At least one <see cref="ReadPatternRole.Prompt"/> or <see cref="ReadPatternRole.Expect"/> pattern in <see cref="ReadMode.Pattern"/>; none in <see cref="ReadMode.Quiet"/>.</value>
	public IReadOnlyList<ReadPattern> Patterns { get; init; } = [];

	/// <summary>Gets how long the channel must stay silent after a match before the read returns, or, in <see cref="ReadMode.Quiet"/>, the quiet period that ends the read.</summary>
	/// <value>Zero by default. Positive in <see cref="ReadMode.Quiet"/>; not greater than <see cref="Timeout"/>. A matched pattern that names its own (<see cref="ReadPattern.Settle"/>) uses that one instead.</value>
	public TimeSpan Settle { get; init; } = TimeSpan.Zero;

	/// <summary>Gets the time the read may take in total.</summary>
	/// <value>A positive duration, measured from the start of the read.</value>
	public required TimeSpan Timeout { get; init; }

	/// <summary>Gets the maximum number of characters the read collects.</summary>
	/// <value>A positive count; <see cref="DEFAULT_MAX_LENGTH"/> by default.</value>
	public int MaxLength { get; init; } = DEFAULT_MAX_LENGTH;

	/// <summary>Gets whether a prompt that arrives in pieces is assembled before it is matched.</summary>
	/// <value><see langword="false"/> by default. When set, the last line that holds the base prompt but no terminator is waited on for up to 250 ms per piece and 2 s in total.</value>
	public bool AssemblePrompt { get; init; }

	/// <summary>Finds every problem with this specification.</summary>
	/// <returns>One short fixed message per problem, naming the member; empty when the specification is valid. All problems are reported, not only the first.</returns>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (!Enum.IsDefined(Mode))
		{
			problems.Add($"{nameof(Mode)}: is not a defined mode.");
		}

		if (Timeout <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(Timeout)}: must be positive.");
		}

		if (MaxLength <= 0)
		{
			problems.Add($"{nameof(MaxLength)}: must be positive.");
		}

		if (Settle < TimeSpan.Zero)
		{
			problems.Add($"{nameof(Settle)}: must not be negative.");
		}
		else if (Timeout > TimeSpan.Zero && Settle > Timeout)
		{
			problems.Add($"{nameof(Settle)}: must not exceed {nameof(Timeout)}.");
		}

		ValidatePatterns(problems);

		if (Mode == ReadMode.Quiet)
		{
			if (Settle <= TimeSpan.Zero)
			{
				problems.Add($"{nameof(Settle)}: must be positive in quiet mode, because it is the quiet period.");
			}

			if (AssemblePrompt)
			{
				problems.Add($"{nameof(AssemblePrompt)}: is not available in quiet mode.");
			}
		}

		return problems;
	}

	private void ValidatePatterns(List<string> problems)
	{
		if (Mode == ReadMode.Quiet)
		{
			if (Patterns.Count > 0)
			{
				problems.Add($"{nameof(Patterns)}: must be empty in quiet mode.");
			}

			return;
		}

		bool endsRead = false;
		bool hasPrompt = false;
		for (int index = 0; index < Patterns.Count; index++)
		{
			ReadPattern? pattern = Patterns[index];
			if (pattern is null)
			{
				problems.Add($"{nameof(Patterns)}[{index}]: must not be null.");
				continue;
			}

			if (!Enum.IsDefined(pattern.Role))
			{
				problems.Add($"{nameof(Patterns)}[{index}].{nameof(ReadPattern.Role)}: is not a defined role.");
			}

			if (PatternCheck.Problem(pattern.Pattern, pattern.Options) is { } reason)
			{
				problems.Add($"{nameof(Patterns)}[{index}].{nameof(ReadPattern.Pattern)}: {reason}.");
			}

			if (pattern.Settle is { } own && own < TimeSpan.Zero)
			{
				problems.Add($"{nameof(Patterns)}[{index}].{nameof(ReadPattern.Settle)}: must not be negative.");
			}

			endsRead |= pattern.Role is ReadPatternRole.Prompt or ReadPatternRole.Expect;
			hasPrompt |= pattern.Role == ReadPatternRole.Prompt;
		}

		if (!endsRead)
		{
			problems.Add($"{nameof(Patterns)}: needs at least one prompt or expect pattern in pattern mode, because a refusal alone never ends a read successfully.");
		}

		if (AssemblePrompt && !hasPrompt)
		{
			problems.Add($"{nameof(AssemblePrompt)}: needs a prompt pattern to assemble.");
		}
	}
}
