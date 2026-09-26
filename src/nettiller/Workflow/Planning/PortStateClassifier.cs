// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Classifies an interface's <see cref="PortState"/> from the output of its platform's status command.
/// </summary>
/// <remarks>
/// <para>
/// A state is only ever reported from a positive match, and an output that matches no known pattern is <see cref="PortState.Unknown"/>: the platform's data (<see cref="PortPlatformProfile"/>) says what
/// each state looks like, and nothing is assumed for what it does not cover. The checks run in a fixed order, the most specific first: not-found, then err-disabled, then administratively down. After those
/// the output must say that the link is up (<see cref="PortPlatformProfile.OperUpPatterns"/>) or that it is down (<see cref="PortPlatformProfile.OperDownPatterns"/>): an output that matches neither (a banner, a
/// different command's text, a wording the profile does not know, any platform that has no such patterns) is <see cref="PortState.Unknown"/>, and so is an output that matches both, because it contradicts itself.
/// </para>
/// <para>
/// Patterns are evaluated the same way as a guard or verification (<see cref="PatternEvaluator"/>): case-sensitively, with <c>RegexOptions.Multiline</c>, and the linear-time engine. Output that was cut at the
/// worker's limit is never classified from what is left: it always yields <see cref="PortState.Unknown"/>, because the marker that would have proven the state may be exactly what was cut off. Empty or
/// whitespace-only output also yields <see cref="PortState.Unknown"/>, except for a platform whose status read answers a missing interface with nothing at all (<see cref="PortPlatformProfile.EmptyReplyIsNotFound"/>):
/// there it yields <see cref="PortState.NotFound"/>, since no pattern can say it (a pattern never runs on empty output).
/// </para>
/// </remarks>
internal static class PortStateClassifier
{
	/// <summary>
	/// Classifies an interface's state.
	/// </summary>
	/// <param name="profile">The interface's platform profile.</param>
	/// <param name="output">The output of <see cref="PortPlatformProfile.StatusCommand"/> for the interface.</param>
	/// <param name="outputIncomplete">Whether <paramref name="output"/> was cut at the worker's output limit.</param>
	/// <returns>The classified state.</returns>
	public static PortState Classify(PortPlatformProfile profile, string output, bool outputIncomplete)
	{
		ArgumentNullException.ThrowIfNull(profile);
		ArgumentNullException.ThrowIfNull(output);

		if (outputIncomplete)
		{
			return PortState.Unknown;
		}

		if (string.IsNullOrWhiteSpace(output))
		{
			return profile.EmptyReplyIsNotFound ? PortState.NotFound : PortState.Unknown;
		}

		if (MatchesAny(output, profile.NotFoundPatterns))
		{
			return PortState.NotFound;
		}

		if (MatchesAny(output, profile.ErrDisabledPatterns))
		{
			return PortState.ErrDisabled;
		}

		if (MatchesAny(output, profile.AdminDownPatterns))
		{
			return PortState.AdminDown;
		}

		// The link is up or down only when the output says so; an output that says both is as unknown as one that says neither.
		bool linkUp = MatchesAny(output, profile.OperUpPatterns);
		bool linkDown = MatchesAny(output, profile.OperDownPatterns);
		if (linkUp == linkDown)
		{
			return PortState.Unknown;
		}

		return linkUp ? PortState.Up : PortState.OperDown;
	}

	/// <summary>
	/// Reads the interface's full name from the output of its platform's status command.
	/// </summary>
	/// <param name="profile">The interface's platform profile.</param>
	/// <param name="output">The output of <see cref="PortPlatformProfile.StatusCommand"/> for the interface.</param>
	/// <param name="outputIncomplete">Whether <paramref name="output"/> was cut at the worker's output limit.</param>
	/// <returns>
	/// The name the device reports (for example <c>GigabitEthernet0/1</c> for an input of <c>Gi0/1</c>), or <see langword="null"/> when the platform
	/// reports none, the output is incomplete, or the captured text is not a valid interface name. Device output is never trusted as a command argument
	/// without passing <see cref="PortDownInputValidation.IsValidInterfaceName"/>.
	/// </returns>
	public static string? ReadDeviceName(PortPlatformProfile profile, string output, bool outputIncomplete)
	{
		ArgumentNullException.ThrowIfNull(profile);
		ArgumentNullException.ThrowIfNull(output);

		if (outputIncomplete || profile.NameRegex is null || string.IsNullOrWhiteSpace(output))
		{
			return null;
		}

		Match match = profile.NameRegex.Match(output);
		string? name = match.Success ? match.Groups["name"].Value : null;
		return PortDownInputValidation.IsValidInterfaceName(name) ? name : null;
	}

	private static bool MatchesAny(string output, IReadOnlyList<string> patterns)
	{
		foreach (string pattern in patterns)
		{
			if (PatternEvaluator.Evaluate(output, [pattern], null).Passed)
			{
				return true;
			}
		}

		return false;
	}
}
