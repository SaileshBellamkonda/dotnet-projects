// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// One command the engine sends while it prepares a session, and what it expects back.
/// </summary>
/// <remarks>
/// <para>
/// Preparation finds the first prompt, then runs the steps of the platform in order. After each step the engine settles (waits for the channel to be silent for the setup settle time of
/// <see cref="TimingSpec"/>), so a device that repaints its prompt after the echo does not leave text behind that the next read mistakes for output.
/// </para>
/// <para>
/// By default a step sends the command, reads the echo of the command (<see cref="VerifyEcho"/>), and then reads up to the prompt. A step whose echo cannot be relied on yet (the terminal width is
/// not set) turns the echo check off and names the text to wait for in <see cref="Expect"/>.
/// </para>
/// </remarks>
public sealed record SetupStep
{
	/// <summary>Gets the command to send.</summary>
	/// <value>One line of printable text.</value>
	public required string Command { get; init; }

	/// <summary>Gets the regular expression that ends the read of the reply.</summary>
	/// <value>A .NET regular expression, or <see langword="null"/> (the default) to read up to the prompt.</value>
	public string? Expect { get; init; }

	/// <summary>Gets the options <see cref="Expect"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ExpectOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets whether the echo of the command is read before the reply.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool VerifyEcho { get; init; } = true;

	/// <summary>Gets the time the step may take.</summary>
	/// <value>A positive duration, or <see langword="null"/> (the default) for <see cref="TimingSpec.PreparationTimeout"/>.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets how long the channel must be silent after the step.</summary>
	/// <value>A non-negative duration, or <see langword="null"/> (the default) for <see cref="TimingSpec.SetupSettle"/>.</value>
	public TimeSpan? Settle { get; init; }

	/// <summary>Gets whether a failure of the step is ignored.</summary>
	/// <value><see langword="false"/> by default. A step that some versions of the platform reject is optional.</value>
	public bool Optional { get; init; }

	/// <summary>Gets whether the engine finds the prompt again after the step.</summary>
	/// <value><see langword="false"/> by default. Set when the step changes how the device draws its prompt (Nokia SR Linux switches to its plain CLI engine).</value>
	public bool RefreshPrompt { get; init; }

	/// <summary>Gets what the step is for.</summary>
	/// <value><see cref="SetupStepRole.Other"/> by default.</value>
	public SetupStepRole Role { get; init; } = SetupStepRole.Other;

	/// <summary>Adds every problem with this step to a list.</summary>
	/// <param name="path">The path of this step.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Command(violations, $"{path}.{nameof(Command)}", Command);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Expect)}", Expect, ExpectOptions, required: false);

		if (Timeout is { } timeout)
		{
			DescriptorChecks.Positive(violations, $"{path}.{nameof(Timeout)}", timeout);
		}

		if (Settle is { } settle)
		{
			DescriptorChecks.Settle(violations, $"{path}.{nameof(Settle)}", settle);
		}

		if (!Enum.IsDefined(Role))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Role)}", "The role is not a defined role.");
		}

		if (!VerifyEcho && Expect is null)
		{
			DescriptorChecks.Add(violations, path, "A step that does not verify the echo needs an expected text, because the reply could otherwise be read from a stale prompt.");
		}
	}
}
