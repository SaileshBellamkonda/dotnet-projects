// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a platform writes its running configuration to storage, and how the reply to that command is judged.
/// </summary>
/// <remarks>
/// <para>
/// A save is judged from its own reply and from nothing else. A reply that matches an <see cref="ErrorPattern"/> of scope <see cref="ErrorScope.Save"/> is a failure. When
/// <see cref="SuccessPatterns"/> or <see cref="EmptyReplyIsSuccess"/> is declared, the reply must also match one of the patterns or be empty to count as a success, so an unexpected reply is a failure
/// rather than a silent pass. A save with neither declared is judged by the error patterns alone; a platform should declare a positive marker as soon as one has been captured from a device.
/// A warning printed when the session leaves configuration mode afterwards is no evidence either way.
/// </para>
/// <para>
/// A platform without a <see cref="SaveSpec"/> has nothing to save (a commit persists on a candidate platform; Linux and FortiOS apply lines as they are typed), and a request to save is refused
/// before a session is opened.
/// </para>
/// </remarks>
public sealed record SaveSpec
{
	/// <summary>Gets the save command.</summary>
	/// <value>One line of printable text, for example <c>write memory</c>.</value>
	public required string Command { get; init; }

	/// <summary>Gets the mode the engine puts the session in before it sends the command.</summary>
	/// <value>A known mode, or <see langword="null"/> (the default) to send the command in whatever mode the session is in. IOS saves from <see cref="PlatformMode.Enable"/>, VyOS from <see cref="PlatformMode.Config"/>.</value>
	public PlatformMode? RunsIn { get; init; }

	/// <summary>Gets whether the engine sends an Enter key and reads the prompt before it sends the command.</summary>
	/// <value><see langword="false"/> by default. Set it for a device that repaints the prompt of a mode the session was just put in.</value>
	public bool ProbePromptFirst { get; init; }

	/// <summary>Gets whether the engine leaves the mode named by <see cref="RunsIn"/> after the command, before it judges the reply.</summary>
	/// <value><see langword="false"/> by default; only a configuration mode can be left. The save is judged from its own reply, so what leaving the mode prints (VyOS warns that changes were not saved) is no evidence either way.</value>
	public bool LeavesMode { get; init; }

	/// <summary>Gets whether the device asks for a confirmation after the command.</summary>
	/// <value><see langword="false"/> by default. The question is recognized by <see cref="ConfirmPattern"/>; a device that does not ask is not answered.</value>
	public bool Confirm { get; init; }

	/// <summary>Gets the regular expression that recognizes the question of the confirmation.</summary>
	/// <value>A .NET regular expression; required by <see cref="Confirm"/> and <see langword="null"/> otherwise.</value>
	public string? ConfirmPattern { get; init; }

	/// <summary>Gets the options <see cref="ConfirmPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ConfirmPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets what is typed to the confirmation.</summary>
	/// <value>One line of printable text; empty by default, which types the Enter key.</value>
	public string ConfirmResponse { get; init; } = string.Empty;

	/// <summary>Gets the regular expressions of which one must match the reply of a successful save.</summary>
	/// <value>A list of .NET regular expressions evaluated case-exactly; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> SuccessPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets whether an empty reply to the save is a success.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool EmptyReplyIsSuccess { get; init; }

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Command(violations, $"{path}.{nameof(Command)}", Command);
		DescriptorChecks.Command(violations, $"{path}.{nameof(ConfirmResponse)}", ConfirmResponse, required: false);

		if (RunsIn is { } mode && (!Enum.IsDefined(mode) || mode == PlatformMode.Unknown))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(RunsIn)}", "The mode must be a known mode.");
		}

		if (!Confirm && (!string.IsNullOrEmpty(ConfirmResponse) || ConfirmPattern is not null))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmResponse)}", "A confirmation response or question without a confirmation.");
		}

		if (Confirm && ConfirmPattern is null)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmPattern)}", "A confirmation needs the pattern that recognizes its question.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ConfirmPattern)}", ConfirmPattern, ConfirmPatternOptions, required: false);

		if (LeavesMode && RunsIn is not (PlatformMode.Config or PlatformMode.Candidate))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(LeavesMode)}", "Only a save that runs in a configuration mode can leave it.");
		}

		for (int index = 0; index < SuccessPatterns.Count; index++)
		{
			DescriptorChecks.Pattern(violations, $"{path}.{nameof(SuccessPatterns)}[{index}]", SuccessPatterns[index], RegexOptions.None);
		}
	}
}
