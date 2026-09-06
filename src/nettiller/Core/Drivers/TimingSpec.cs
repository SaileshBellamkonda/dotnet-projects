// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The waiting times a platform needs, as hints to the read engine.
/// </summary>
/// <remarks>
/// <para>
/// A read ends as soon as its pattern matches and then settles: it watches the channel for the settle time so that text a device repaints after the match is seen (the last prompt wins).
/// Setup steps and mode checks settle for 200 ms by default, because devices repaint their prompt and the typed line right after the echo; commands settle for no time, because a command that
/// has produced its prompt is finished. A platform that is known to behave differently says so here. The times are measured with the session's <see cref="TimeProvider"/>.
/// </para>
/// <para>
/// None of these is a pause: the engine never sleeps for them, it keeps reading until the channel has been silent for the time.
/// </para>
/// <para>
/// A device that is silent after its prompt costs the whole settle time, so the number of windows is what a session opens with: one for each read that precedes a write, and one for the last read, which the
/// first command of the caller would otherwise meet. A setup that writes four times costs four windows (800 ms with the default). A read that only synchronizes on the echo of a line has no window of its own,
/// because the read of the reply that follows it has the window.
/// </para>
/// <para>
/// A pattern of a read may name a settle time of its own (<see cref="ReadPattern.Settle"/>). The prompt for the password that answers the user name in a dialog login (<see cref="DialogLoginSpec"/>) is a
/// question the device asks in answer to what was typed and then waits on, so it has no window: a login that asks for both credentials pays two windows (the prompt for the user name and the first prompt).
/// </para>
/// </remarks>
public sealed record TimingSpec
{
	/// <summary>Gets how long the channel must be silent after a setup step.</summary>
	/// <value>200 ms by default.</value>
	public TimeSpan SetupSettle { get; init; } = TimeSpan.FromMilliseconds(200);

	/// <summary>Gets how long the channel must be silent after the read of a mode check.</summary>
	/// <value>200 ms by default.</value>
	public TimeSpan ModeCheckSettle { get; init; } = TimeSpan.FromMilliseconds(200);

	/// <summary>Gets how long the channel must be silent after the prompt that ends a command.</summary>
	/// <value>Zero by default.</value>
	public TimeSpan CommandSettle { get; init; } = TimeSpan.Zero;

	/// <summary>Gets the time the whole preparation of a session, or one setup step without a time of its own, may take.</summary>
	/// <value>20 seconds by default.</value>
	public TimeSpan PreparationTimeout { get; init; } = TimeSpan.FromSeconds(20);

	/// <summary>Gets the time to wait for each reply of a commit.</summary>
	/// <value>120 seconds by default.</value>
	public TimeSpan CommitTimeout { get; init; } = TimeSpan.FromSeconds(120);

	/// <summary>Gets the time to wait for the reply of a save.</summary>
	/// <value>100 seconds by default.</value>
	public TimeSpan SaveTimeout { get; init; } = TimeSpan.FromSeconds(100);

	/// <summary>Gets the time to wait for the device to print its configuration.</summary>
	/// <value>100 seconds by default.</value>
	public TimeSpan ConfigRetrievalTimeout { get; init; } = TimeSpan.FromSeconds(100);

	/// <summary>Gets the time to wait for each further piece of a prompt that arrives in pieces.</summary>
	/// <value>250 ms by default.</value>
	public TimeSpan PromptPieceWait { get; init; } = TimeSpan.FromMilliseconds(250);

	/// <summary>Gets the time to wait in total for a prompt that arrives in pieces.</summary>
	/// <value>2 seconds by default; not less than <see cref="PromptPieceWait"/>.</value>
	/// <remarks>It is also the time a leaving command waits for its reply when <see cref="ConfigSpec.ExitTimeoutDefersToModeCheck"/> leaves the verdict to the check of the mode.</remarks>
	public TimeSpan PromptTotalWait { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Settle(violations, $"{path}.{nameof(SetupSettle)}", SetupSettle);
		DescriptorChecks.Settle(violations, $"{path}.{nameof(ModeCheckSettle)}", ModeCheckSettle);
		DescriptorChecks.Settle(violations, $"{path}.{nameof(CommandSettle)}", CommandSettle);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(PreparationTimeout)}", PreparationTimeout);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(CommitTimeout)}", CommitTimeout);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(SaveTimeout)}", SaveTimeout);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(ConfigRetrievalTimeout)}", ConfigRetrievalTimeout);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(PromptPieceWait)}", PromptPieceWait);
		DescriptorChecks.Positive(violations, $"{path}.{nameof(PromptTotalWait)}", PromptTotalWait);

		if (PromptPieceWait > PromptTotalWait)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(PromptTotalWait)}", $"The total wait must not be shorter than {nameof(PromptPieceWait)}.");
		}
	}
}
