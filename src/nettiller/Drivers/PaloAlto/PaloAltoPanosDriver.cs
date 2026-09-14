// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Palo Alto Networks PAN-OS driver: a firewall with a candidate configuration that every administrator shares, and a commit that is a job of the device.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the PAN-OS platform description): the prompts with the <c>[edit]</c> line above the configuration prompt, the text of a firewall that is still starting, the three setup commands, the
/// configuration mode, the shared candidate and how it is read and discarded, and the commit with the text that marks a job as done. The class adds what data cannot say: a commit whose options compose
/// (<see cref="PaloAltoPanosCommitOptions"/>).
/// </para>
/// <para>
/// <b>Commit.</b> A request (<see cref="CommitRequest"/>) is planned from the description. A commit that needs more than the request can say is planned by this class from <see cref="PaloAltoPanosCommitOptions"/>; the
/// marker of success, the characters a comment must not hold, and the commit that leaves the configuration mode come from the description either way. The commit job is read as one wait that starts at the commit line: the reply
/// is the line that announces the job, progress text with percentages, the result, and the configuration prompt. The commit is a success only when the text after the echo of the commit line holds the marker of success, so a
/// job that fails, at any point of its progress, is a rejected configuration whose exception carries the job text. The session leaves the configuration mode after the job, also when it started inside it. A wait that runs
/// out after the commit line was written, or a pattern that runs out of match time on its reply, leaves the outcome unknown.
/// </para>
/// <para>
/// Serves <c>paloalto_panos</c>, over SSH and Telnet. PAN-OS has no enable mode and no save command, and it can read only the running configuration.
/// </para>
/// </remarks>
internal sealed partial class PaloAltoPanosDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="PaloAltoPanosDriver"/> class.</summary>
	public PaloAltoPanosDriver()
		: base(PanOsPlatform.Descriptor)
	{
	}

	/// <summary>Gets whether the host left the automatic rollback of failed sends on (<see cref="PaloAltoDriverOptions.AutomaticRollback"/>).</summary>
	/// <value><see langword="true"/> by default.</value>
	internal bool AutomaticRollback { get; init; } = true;

	/// <inheritdoc/>
	public override bool RollsBackFailedSends => AutomaticRollback && base.RollsBackFailedSends;

	/// <summary>Commits the candidate configuration with the options of PAN-OS.</summary>
	/// <param name="session">The session.</param>
	/// <param name="options">What the commit is to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the device output of entering the configuration mode (when needed), of the commit job, and of leaving the configuration mode.</returns>
	/// <exception cref="ArgumentException">Thrown, before anything is sent, when <paramref name="options"/> names a partial option without <see cref="PaloAltoPanosCommitOptions.Partial"/>, is a partial commit that names nothing, holds a virtual system name with characters the platform cannot carry, or holds a comment with a quote, a backslash, or a control character.</exception>
	/// <exception cref="DeviceConfigException">Thrown when the job ends without the marker of success; <see cref="DeviceConfigException.Output"/> carries the job text.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when the result of the job does not arrive within <see cref="PaloAltoPanosCommitOptions.ReadTimeout"/>, when a pattern that reads or judges the reply runs out of match time, or when the configuration mode cannot be left after the job; the commit may or may not have been applied.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal async Task<string> CommitAsync(DeviceSession session, PaloAltoPanosCommitOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(options);

		// The options are judged before the session is touched: a refusal writes nothing and leaves the shell as it was.
		CommitPlan plan = PlanOf(options);
		return await CommitWithAsync(session, (context, token) => CommitPlanAsync(context, plan, token), options.Comment, DetailOf(options), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the plan of a commit from the options of PAN-OS.</summary>
	/// <param name="options">What the commit is to be.</param>
	/// <returns>The plan, with the line, the marker of success, the wait, and what the engine does around the line. Nothing has been sent.</returns>
	/// <exception cref="ArgumentException">Thrown when the options hold an unsupported combination or a text the platform cannot carry; the message names the rule and never quotes the comment or the name.</exception>
	internal CommitPlan PlanOf(PaloAltoPanosCommitOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		ThrowIfRefused(options);

		CommitSpec spec = Descriptor.Commit;
		return PlanOf(spec, LineOf(options), CommitVariant.Plain, ReadBudget(options.ReadTimeout), spec.SuccessPatterns, spec.EmptyReplyIsSuccess, spec.Questions);
	}
}
