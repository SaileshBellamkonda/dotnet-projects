// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a session enters and leaves the mode in which configuration lines are typed.
/// </summary>
/// <remarks>
/// <para>
/// A platform without a <see cref="ConfigSpec"/> (<see cref="PlatformDescriptor.Config"/> is <see langword="null"/>) has no configuration mode, and a request to configure it is refused before a
/// session is opened. The mode a successful entry reaches is the one named by <see cref="TargetMode"/> and is recognized by the matching rule of <see cref="PromptSpec.Modes"/>.
/// </para>
/// <para>
/// A Linux host has no configuration mode of its own: configuring it means being root. That is <see cref="IsEnableMode"/>: entering and leaving are the enable steps of
/// <see cref="PlatformDescriptor.Enable"/>, and the two commands here stay empty.
/// </para>
/// <para>
/// A device may refuse to leave: VyOS answers <c>exit</c> with <c>Cannot exit: configuration modified</c> while the candidate holds changes. <see cref="ExitRefusalPattern"/> recognizes such a
/// reply and <see cref="ExitRefusalCommand"/> is what the engine then sends (<c>exit discard</c>). It is sent on every refusal, so the author of the description chooses a command that agrees with the candidate rules of <see cref="CommitSpec"/>.
/// </para>
/// </remarks>
public sealed record ConfigSpec
{
	/// <summary>Gets whether the configuration mode is the privileged mode itself.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IsEnableMode { get; init; }

	/// <summary>Gets the mode a successful entry reaches.</summary>
	/// <value><see cref="PlatformMode.Config"/> (the default) or <see cref="PlatformMode.Candidate"/>.</value>
	public PlatformMode TargetMode { get; init; } = PlatformMode.Config;

	/// <summary>Gets the command that enters the mode.</summary>
	/// <value>One line of printable text, for example <c>configure terminal</c>; empty when <see cref="IsEnableMode"/> is set.</value>
	public string EnterCommand { get; init; } = string.Empty;

	/// <summary>Gets the regular expression that ends the read of the reply to the entering command.</summary>
	/// <value>A .NET regular expression, or <see langword="null"/> (the default) to read up to the prompt.</value>
	public string? EnterExpect { get; init; }

	/// <summary>Gets the options <see cref="EnterExpect"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions EnterExpectOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the command that leaves the mode.</summary>
	/// <value>One line of printable text, for example <c>end</c>; empty when <see cref="IsEnableMode"/> is set.</value>
	public string ExitCommand { get; init; } = string.Empty;

	/// <summary>Gets the regular expression that ends the read of the reply to the leaving command.</summary>
	/// <value>A .NET regular expression, or <see langword="null"/> (the default) to read up to the prompt.</value>
	public string? ExitExpect { get; init; }

	/// <summary>Gets the options <see cref="ExitExpect"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ExitExpectOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the regular expression that recognizes a refusal to leave the mode.</summary>
	/// <value>A .NET regular expression, or <see langword="null"/> (the default) when the device never refuses. Set together with <see cref="ExitRefusalCommand"/>.</value>
	public string? ExitRefusalPattern { get; init; }

	/// <summary>Gets the command sent after a refusal to leave the mode.</summary>
	/// <value>One line of printable text, or <see langword="null"/> (the default). Set together with <see cref="ExitRefusalPattern"/>.</value>
	public string? ExitRefusalCommand { get; init; }

	/// <summary>Gets whether a reply to the leaving command that never ends where it should is left to the check of the mode.</summary>
	/// <value><see langword="false"/> by default: a leaving command whose reply does not end at <see cref="ExitExpect"/> or at the refusal fails as a read timeout after the read timeout of the session. When <see langword="true"/> the read
	/// that runs out of time is not an error, and the check of the mode afterwards decides: a session that is still in the mode fails with a <see cref="DeviceModeException"/>, one that left it succeeds.
	/// A platform needs this when <see cref="ExitExpect"/> names a prompt that a device which ignores the command never prints (VyOS shows its configuration prompt again).</value>
	/// <remarks>
	/// The read that is left to the check of the mode waits for <see cref="TimingSpec.PromptTotalWait"/> and not for the read timeout of the session: a device that obeys the command shows its prompt at once,
	/// and a wait for one that ignores it would outlast the time the close of the session has to write the verifying Enter and the logout.
	/// </remarks>
	public bool ExitTimeoutDefersToModeCheck { get; init; }

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		if (TargetMode is not (PlatformMode.Config or PlatformMode.Candidate))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(TargetMode)}", "The target mode must be a configuration mode: Config or Candidate.");
		}

		if (IsEnableMode)
		{
			if (!string.IsNullOrEmpty(EnterCommand) || !string.IsNullOrEmpty(ExitCommand))
			{
				DescriptorChecks.Add(violations, path, "A configuration mode that is the privileged mode has no commands of its own: the enable steps enter and leave it.");
			}
		}
		else
		{
			DescriptorChecks.Command(violations, $"{path}.{nameof(EnterCommand)}", EnterCommand);
			DescriptorChecks.Command(violations, $"{path}.{nameof(ExitCommand)}", ExitCommand);
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(EnterExpect)}", EnterExpect, EnterExpectOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ExitExpect)}", ExitExpect, ExitExpectOptions, required: false);

		if ((ExitRefusalPattern is null) != (ExitRefusalCommand is null))
		{
			DescriptorChecks.Add(violations, path, "The refusal pattern and the refusal command are set together or not at all.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ExitRefusalPattern)}", ExitRefusalPattern, RegexOptions.None, required: false);
		DescriptorChecks.Command(violations, $"{path}.{nameof(ExitRefusalCommand)}", ExitRefusalCommand, required: false);
	}
}
