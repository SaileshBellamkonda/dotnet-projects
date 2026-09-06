// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A probe that recognizes a platform: the text to look at (the reply to a command, or what the device printed at login) and the pattern it must match.
/// </summary>
/// <remarks>
/// <para>
/// Detection opens a session with a generic driver, collects what the device prints at login, sends the command of each signature once (commands that several signatures share are sent once), and scores the
/// platforms whose pattern matched with their <see cref="Priority"/>: the score of a platform is the highest priority among its signatures that matched. The reply is what follows the echo of the command; the pattern
/// must not be fooled by the prompt that ends it, nor by what another system prints to the same command: a Linux shell and a VyOS shell both answer <c>uname -a</c>, so the VyOS signature probes a command only VyOS understands. The signature belongs to the description of
/// the platform that carries it, so the platform it names is always a registered one.
/// </para>
/// <para>
/// A reply that reads as an error (an unknown command) is not matched against any signature of its command. The commands are read-only; detection never sends a line that changes the configuration.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record DetectionSignature
{
	/// <summary>The lowest priority.</summary>
	public const int MIN_PRIORITY = 1;

	/// <summary>The highest priority, and so the highest accuracy of a detection result.</summary>
	public const int MAX_PRIORITY = 99;

	/// <summary>The priority of a fingerprint that only one platform prints: the platform ranks above every platform whose fingerprint is shared.</summary>
	public const int SPECIFIC_PRIORITY = 90;

	/// <summary>The priority of a fingerprint that a family of platforms, or every system on the same host kind, prints: it ranks below the specific fingerprint of any platform of the family.</summary>
	public const int SHARED_PRIORITY = 75;

	/// <summary>Gets the text the pattern is matched against.</summary>
	/// <value><see cref="DetectionSource.Command"/> by default.</value>
	public DetectionSource Source { get; init; } = DetectionSource.Command;

	/// <summary>Gets the command to send.</summary>
	/// <value>One line of printable text for <see cref="DetectionSource.Command"/>; empty for <see cref="DetectionSource.LoginText"/>.</value>
	public string Command { get; init; } = string.Empty;

	/// <summary>Gets the regular expression the text must match.</summary>
	/// <value>A .NET regular expression that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options the expression is evaluated with.</summary>
	/// <value><see cref="RegexOptions.IgnoreCase"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.IgnoreCase;

	/// <summary>Gets the score of a match; the platform with the highest score wins.</summary>
	/// <value>A number from <see cref="MIN_PRIORITY"/> to <see cref="MAX_PRIORITY"/>; 50 by default. A signature at or above <see cref="DeviceTypeDetectionOptions.EarlyStopAccuracy"/> (by default <see cref="SPECIFIC_PRIORITY"/>) ends detection as soon as its command has been judged.</value>
	public int Priority { get; init; } = 50;

	/// <summary>Adds every problem with this signature to a list.</summary>
	/// <param name="path">The path of this signature.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		if (!Enum.IsDefined(Source))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Source)}", "The source is not a defined source.");
		}
		else if (Source == DetectionSource.Command)
		{
			DescriptorChecks.Command(violations, $"{path}.{nameof(Command)}", Command);
		}
		else if (Command.Length > 0)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Command)}", "A signature on the login text sends no command.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Pattern)}", Pattern, Options);

		if (Priority is < MIN_PRIORITY or > MAX_PRIORITY)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Priority)}", $"The priority must be between {MIN_PRIORITY} and {MAX_PRIORITY}.");
		}
	}
}
