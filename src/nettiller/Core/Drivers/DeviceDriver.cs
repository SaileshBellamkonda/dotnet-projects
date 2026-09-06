// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The platform-specific behaviour of a device session: a data description of the platform and the few algorithms that data cannot express.
/// </summary>
/// <remarks>
/// <para>
/// A driver is built on a <see cref="PlatformDescriptor"/>, which holds everything about a platform that is data: the prompt and its modes, the setup commands, the enable and configuration
/// steps, the error patterns, the commit and save model, and the timing. The engine reads the capabilities of a platform only through the <see langword="virtual"/> members of this class, whose
/// base implementations read the descriptor, so a subclass (a plug-in, a test) that overrides one is honoured everywhere.
/// </para>
/// <para>
/// The algorithms are <see langword="protected internal virtual"/> hooks that receive a <see cref="DriverContext"/>: <see cref="LoginAsync"/>, <see cref="PrepareAsync"/>,
/// <see cref="EnterEnableAsync(DriverContext, string?, CancellationToken)"/>, <see cref="ExitEnableAsync"/>, <see cref="EnterConfigAsync"/>, <see cref="ExitConfigAsync"/>, <see cref="SaveAsync"/>, <see cref="CommitAsync"/>, and
/// <see cref="CleanupAsync"/>. Their base implementations run the flows the descriptor describes, so a platform whose
/// behaviour is all data needs only a subclass that passes its description to the constructor (the class is abstract
/// and the constructor protected); a vendor class overrides only the hook
/// that is genuinely different. A hook sees the device only through the context, so it cannot bypass the output limit, the secret scrubbing, or the logging.
/// </para>
/// <para>
/// A driver in another assembly reaches the engine through the protected members of this class, and needs no <c>InternalsVisibleTo</c> grant. <see cref="CommitPlanAsync"/> runs a <see cref="CommitPlan"/> the driver built, and
/// <see cref="CommitWithAsync"/> and <see cref="RunDriverAsync{T}"/> run an operation the driver built under the rules of a <see cref="DeviceSession"/>. The static members <see cref="RequireComplete"/>, <see cref="PlanOf"/>,
/// <see cref="ReadBudget"/>, <see cref="RunSetupAsync"/>, <see cref="RunStepsAsync"/>, <see cref="QuestionMap{T}"/>, <see cref="EchoOf"/>, <see cref="EnterEnableAsync(DriverContext, string?, string, bool, CancellationToken)"/>,
/// <see cref="IsPrivileged"/> and <see cref="SendLineAsync"/> are the flows of the description that a hook of the driver reuses where only a part of the base behaviour differs. A driver that counts the lines a device holds
/// after a rejection overrides <see cref="RetainedLineCountAfterRejection"/>, and one that answers the question of a save in its own way overrides <see cref="SaveWithAnswerAsync"/>.
/// </para>
/// <para>
/// A driver instance is created per session (see <see cref="DeviceDriverRegistry"/>), so a subclass may keep per-session state.
/// </para>
/// <para>
/// A driver serves a platform, not a protocol: the registry holds one driver for each base device type, and a session protocol is accepted by the way it logs in, which the description lists
/// (<see cref="PlatformDescriptor.AcceptedLogins"/>). The login of a protocol that carries no authentication (Telnet) is a hook as the others are, <see cref="DialogLoginAsync"/>.
/// </para>
/// </remarks>
public abstract class DeviceDriver
{
	private const string COMMIT_COMMAND = "commit";

	private const int COMMIT_ABBREVIATION_MINIMUM_LENGTH = 3;

	/// <summary>Initializes a new instance of the <see cref="DeviceDriver"/> class for a platform.</summary>
	/// <param name="descriptor">The data description of the platform.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="descriptor"/> does not validate; the message lists every problem by path and never quotes a value.</exception>
	protected DeviceDriver(PlatformDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);

		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();
		if (violations.Count > 0)
		{
			throw new ArgumentException(
				"The platform descriptor is not valid: " + string.Join(' ', violations.Select(static violation => $"{violation.Path}: {violation.Message}")),
				nameof(descriptor));
		}

		Descriptor = descriptor;
	}

	/// <summary>Gets the data description of the platform.</summary>
	/// <value>The descriptor given to the constructor, or the one the registry replaced it with (<see cref="ReplaceDescriptor"/>); it is valid.</value>
	protected PlatformDescriptor Descriptor { get; private set; }

	/// <summary>Gets the data description of the platform, for the engine.</summary>
	/// <value>The descriptor given to the constructor.</value>
	internal PlatformDescriptor Platform => Descriptor;

	/// <summary>Replaces the description of the platform, for the registry that created the driver.</summary>
	/// <param name="descriptor">The description; it is the description the driver was given with the names of removed platforms cut out of its template fallbacks, so it is valid when the first one was.</param>
	/// <remarks>The registry calls it once, on the driver it has just created and before the driver is used, so no part of the driver has read the old description yet.</remarks>
	internal void ReplaceDescriptor(PlatformDescriptor descriptor)
	{
		Descriptor = descriptor;
	}

	/// <summary>Gets the default regular expression for configuration-rejection errors on this platform.</summary>
	/// <value>
	/// A .NET regular expression, matched with <see cref="RegexOptions.Multiline"/> and without <see cref="RegexOptions.IgnoreCase"/> unless a pattern turns it on for itself, built from the error patterns of
	/// the descriptor that apply to a configuration line; empty when the platform has no rejection text that can be bound reliably (<c>linux</c>: a shell's replies vary too much).
	/// </value>
	public virtual string DefaultErrorPattern => field ??= DescriptorErrors.Combine(Descriptor, ErrorScope.ConfigLine);

	/// <summary>Gets whether the platform has a commit model.</summary>
	/// <value><see langword="true"/> when the descriptor describes a candidate configuration that a commit makes active.</value>
	public virtual bool SupportsCommit => Descriptor.Commit.Model == CommitModel.Candidate;

	/// <summary>Gets whether configuration entered on this platform takes effect only after a commit.</summary>
	/// <value><see langword="true"/> for a candidate model.</value>
	public virtual bool RequiresCommitToPersist => Descriptor.Commit.Model == CommitModel.Candidate;

	/// <summary>Gets whether the platform discards uncommitted configuration when the session leaves configuration mode or ends.</summary>
	/// <value>The descriptor's discard-on-exit flag.</value>
	public virtual bool DiscardsUncommittedOnExit => Descriptor.Commit.DiscardOnExit;

	/// <summary>Gets whether the platform can discard the changes pending in its candidate configuration and confirm that it is clean again (<see cref="ConfigOptions.DiscardCandidateOnError"/>).</summary>
	/// <value>
	/// <see langword="true"/> when the candidate is shared with other sessions (<see cref="CandidateLifetime.Shared"/>) and the descriptor names a discard command and a way to read the candidate
	/// (<see cref="CommitSpec.CandidateDiffCommand"/> or <see cref="CommitSpec.DirtyPattern"/>). A candidate private to the session is dropped by the device when the session leaves the mode, and a persistent one is
	/// discarded by the engine when the session enters and leaves it, so neither needs the option.
	/// </value>
	public virtual bool SupportsCandidateDiscard =>
		Descriptor.Commit is { Lifetime: CandidateLifetime.Shared, DiscardCommand.Length: > 0 } commit && (commit.CandidateDiffCommand is not null || commit.DirtyPattern is not null);

	/// <summary>Gets whether a send that commits and then fails discards the lines it staged, without the caller asking for it (<see cref="ConfigOptions.AutomaticRollback"/>).</summary>
	/// <value><see langword="true"/> when the descriptor says so (<see cref="CommitSpec.AutomaticRollback"/>) and the platform can discard its candidate (<see cref="SupportsCandidateDiscard"/>).</value>
	public virtual bool RollsBackFailedSends => Descriptor.Commit.AutomaticRollback && SupportsCandidateDiscard;

	/// <summary>Gets whether the platform has a configuration mode.</summary>
	/// <value><see langword="true"/> when the descriptor has a configuration part.</value>
	public virtual bool SupportsConfigMode => Descriptor.Config is not null;

	/// <summary>Gets whether the cleanup of the driver undoes a change that the session made to a setting of the device, a setting that outlives the session.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// <see cref="DeviceSession.DisposeAsync"/> skips the cleanup when the state of the shell is not known, because a shell that is busy would not answer it and the logout would only wait. A driver that returns
	/// <see langword="true"/> here keeps its cleanup in that case, bounded by <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>: leaving the configuration of the device changed is worse than a slower close.
	/// The session also does not abort the transport when it gives up on an operation, so the cleanup still has a connection to write to.
	/// </para>
	/// <para>
	/// Only a change that outlives the session qualifies (the console output mode of a firewall that pages its output). Paging, the terminal width, and the like belong to the session and do not.
	/// </para>
	/// </remarks>
	public virtual bool CleanupRestoresDeviceSettings => false;

	/// <summary>Gets whether the platform has a privileged (enable) mode.</summary>
	/// <value><see langword="true"/> when the descriptor has an enable part.</value>
	public virtual bool SupportsEnableMode => Descriptor.Enable is not null;

	/// <summary>Gets the message of the exception thrown when entering the enable mode failed.</summary>
	/// <value>Fixed text that names no device output; the base text says to check the enable secret.</value>
	protected virtual string EnableFailureMessage => ModeFailureMessages.ENABLE_FAILURE_MESSAGE;

	/// <summary>Determines whether a configuration line is a commit command.</summary>
	/// <param name="line">The configuration line.</param>
	/// <returns><see langword="true"/> when the first word is <c>commit</c> or an abbreviation of at least three letters of it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	public static bool IsCommitLine(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		ReadOnlySpan<char> text = line.AsSpan().Trim();
		int end = text.IndexOfAny(' ', '\t');
		ReadOnlySpan<char> word = end < 0 ? text : text[..end];
		return word.Length >= COMMIT_ABBREVIATION_MINIMUM_LENGTH
			&& word.Length <= COMMIT_COMMAND.Length
			&& COMMIT_COMMAND.AsSpan(0, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Gets the template platform name that selects the parsing templates for a device type.</summary>
	/// <param name="deviceType">The device type the session was opened with, for example <c>cisco_ios</c>.</param>
	/// <returns>The template platform of the descriptor, or <paramref name="deviceType"/> itself when the descriptor names none.</returns>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is <see langword="null"/>, empty, or white space.</exception>
	public virtual string GetTemplatePlatform(string deviceType)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		if (Descriptor.TemplatePlatform is { Length: > 0 } platform)
		{
			return platform;
		}

		return deviceType;
	}

	/// <summary>Gets the template platform names under which the parsing templates of a device type are looked up, in the order they are tried.</summary>
	/// <param name="deviceType">The device type the session was opened with, for example <c>cisco_xe</c>.</param>
	/// <returns>
	/// First the result of <see cref="GetTemplatePlatform(string)"/> for <paramref name="deviceType"/>, then the fallback platforms of the platform description in their order, each name once (names are compared
	/// ignoring case). A list of one name is the common case; IOS XE and the IOS-based wireless controller list <c>cisco_ios</c> after their own name, and VRPv8 lists <c>huawei_vrp</c> after <c>huawei_vrpv8</c>.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// The engine asks the parser for the platforms in this order and stops at the first one that gives records, so a consumer who adds templates for the first platform is used before the fallbacks. A driver of a
	/// plug-in overrides this method to name other fallbacks; the first name should stay the result of <see cref="GetTemplatePlatform(string)"/>.
	/// </remarks>
	public virtual IReadOnlyList<string> GetTemplatePlatforms(string deviceType)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		List<string> platforms = [GetTemplatePlatform(deviceType)];
		foreach (string fallback in Descriptor.TemplateFallbackPlatforms)
		{
			if (!platforms.Contains(fallback, StringComparer.OrdinalIgnoreCase))
			{
				platforms.Add(fallback);
			}
		}

		return platforms.AsReadOnly();
	}

	/// <summary>Gets the command that displays a configuration.</summary>
	/// <param name="source">Which configuration to display.</param>
	/// <returns>The command of <see cref="PlatformDescriptor.Retrieval"/> for <paramref name="source"/>, or <see langword="null"/> when the platform cannot display that configuration.</returns>
	/// <remarks>A driver whose command is not a property of the platform but of the host (the Linux driver, whose command a host names) overrides it.</remarks>
	public virtual string? GetConfigCommand(ConfigSource source) => Descriptor.Retrieval.CommandFor(source);

	/// <summary>Gets the time to wait for the device to print its configuration.</summary>
	/// <value>The <see cref="TimingSpec.ConfigRetrievalTimeout"/> of the descriptor, 100 seconds by default. A caller can ask for another time with <see cref="Configuration.ConfigRetrievalOptions.ReadTimeout"/>.</value>
	public virtual TimeSpan ConfigRetrievalTimeout => Descriptor.Timing.ConfigRetrievalTimeout;

	/// <summary>Checks that a configuration request can be honoured on this platform, before anything is sent.</summary>
	/// <param name="deviceType">The device type, used in messages.</param>
	/// <param name="commands">The configuration lines of the request.</param>
	/// <param name="options">The configuration options of the request.</param>
	/// <exception cref="ArgumentNullException"><paramref name="commands"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A line holds a line break or a control character.</exception>
	/// <exception cref="DeviceUnsupportedException">The options ask for something this platform cannot do (a save or commit it does not have, a discard it cannot make).</exception>
	/// <exception cref="DeviceConfigException">The change would be lost without an error (a commit platform without <see cref="ConfigOptions.CommitAfter"/>); nothing was sent, so its <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/>.</exception>
	/// <remarks>The checks are those of <see cref="Preflight"/>, which reports every problem of a request at once; this method throws for the first one.</remarks>
	public void ThrowIfConfigWouldNotPersist(string deviceType, IReadOnlyCollection<string> commands, ConfigOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(commands);
		ArgumentNullException.ThrowIfNull(options);

		Preflight.ThrowIfConfigWouldNotPersist(this, deviceType, commands as IReadOnlyList<string> ?? [.. commands], options);
	}

	/// <summary>Logs in on the device after the transport authenticated, when the platform asks for more than the transport did.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>The base implementation does nothing: an SSH session is logged in when the transport is. A platform that shows a dialog after login overrides it.</remarks>
	protected internal virtual ValueTask LoginAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;

	/// <summary>Logs in with a dialog in the session: answers the prompts of the device until its first prompt appears.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceAuthenticationException">The device refused the credentials, asked for them again, has no password for the account, or closed the connection before the login was done; the message is fixed text and never carries a credential or device output.</exception>
	/// <remarks>
	/// <para>
	/// The session calls this hook instead of <see cref="LoginAsync"/> when the login of the session protocol is a dialog
	/// in the session (<see cref="TransportLoginStyle.InBandDialog"/>, set by <see cref="TransportDescriptor.Login"/>),
	/// never both, and bounds it by the connection timeout. The base implementation runs the login the
	/// <see cref="PlatformDescriptor.DialogLogin"/> of the platform describes: it reads, answers the prompt for the user name, the prompt for the password and the questions of the platform, and ends at the first prompt. A platform without that
	/// part is reached raw, and nothing is read or written.
	/// </para>
	/// <para>The password is typed at most once. A platform whose login needs more than the description can say overrides this hook and runs the same reads and writes through the context.</para>
	/// </remarks>
	protected internal virtual ValueTask DialogLoginAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.DialogLoginAsync(context, cancellationToken);
	}

	/// <summary>Prepares the session: finds the first prompt and runs the setup steps of the platform.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>The session has already written the Enter sequence. The base implementation waits for the first prompt, makes it the base prompt, and runs the setup steps of the descriptor in order.</remarks>
	protected internal virtual ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.PrepareAsync(context, cancellationToken);
	}

	/// <summary>Enters the privileged (enable) mode.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was already privileged.</returns>
	/// <exception cref="DeviceModeException">The device did not become privileged; the exception does not carry device text.</exception>
	protected internal virtual ValueTask<string> EnterEnableAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.EnterEnableAsync(context, command, EnableFailureMessage, probeAfter: true, cancellationToken);
	}

	/// <summary>Leaves the privileged (enable) mode.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was not privileged.</returns>
	/// <exception cref="DeviceModeException">The device is still privileged after the exit command.</exception>
	protected internal virtual ValueTask<string> ExitEnableAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.ExitEnableAsync(context, cancellationToken);
	}

	/// <summary>Enters the configuration mode.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was already in the mode or the platform has none.</returns>
	/// <exception cref="DeviceModeException">The device did not reach the configuration mode.</exception>
	protected internal virtual ValueTask<string> EnterConfigAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.EnterConfigAsync(context, command, EnableFailureMessage, cancellationToken);
	}

	/// <summary>Leaves the configuration mode.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was not in the mode or the platform has none.</returns>
	/// <exception cref="DeviceModeException">The device is still in the configuration mode after the exit command.</exception>
	protected internal virtual ValueTask<string> ExitConfigAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.ExitConfigAsync(context, cancellationToken);
	}

	/// <summary>Saves the running configuration so that it survives a restart.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The save command, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the platform declares markers of success and the reply holds none; the exception carries no command text and no device output in its message.</exception>
	/// <exception cref="DeviceReadException">A read failed, or a pattern that judges the reply ran out of match time (the inner exception is then the <see cref="RegexMatchTimeoutException"/> and <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>).</exception>
	/// <remarks>
	/// The base implementation puts the session in the mode the save runs in (<see cref="SaveSpec.RunsIn"/>), writes the command, answers the confirmation the device asks for, leaves the mode again when
	/// the descriptor says so, and then judges the reply of the save alone: what leaving the mode prints is not evidence either way. A save that is refused therefore leaves the session where a save
	/// that worked would have left it.
	/// </remarks>
	protected internal virtual ValueTask<string> SaveAsync(DriverContext context, string? command, CancellationToken cancellationToken) =>
		SaveWithAnswerAsync(context, command, confirm: null, confirmResponse: null, cancellationToken);

	/// <summary>Saves the running configuration with the caller's own answer to the question of the device.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The save command, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="confirm"><see langword="false"/> when the device is not going to ask (the save is sent as a plain command, after a prompt probe, and nothing is answered); otherwise the descriptor decides.</param>
	/// <param name="confirmResponse">What is typed to the question, or <see langword="null"/> for the response of the descriptor; it is used only where the descriptor has a question.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the platform declares markers of success and the reply holds none.</exception>
	/// <exception cref="DeviceReadException">A read failed, or a pattern that judges the reply ran out of match time (the inner exception is then the <see cref="RegexMatchTimeoutException"/> and <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>).</exception>
	/// <remarks>
	/// The session calls it only when a caller names an answer; a driver that overrides <see cref="SaveAsync"/> keeps its own flow for the plain save. The base implementation of <see cref="SaveAsync"/> is this method without an answer.
	/// A driver in another assembly overrides it to change the answer (the letter a device reads) and calls the base implementation for the rest of the flow.
	/// </remarks>
	protected internal virtual async ValueTask<string> SaveWithAnswerAsync(DriverContext context, string? command, bool? confirm, string? confirmResponse, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		SaveSpec save = Descriptor.Save
			?? throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' does not support saving the configuration.");
		if (save.Confirm)
		{
			save = confirm == false
				? save with { Confirm = false, ConfirmPattern = null, ConfirmResponse = string.Empty, ProbePromptFirst = true }
				: save with { ConfirmResponse = confirmResponse ?? save.ConfirmResponse };
		}

		// Entering the mode the save runs in changes nothing, so a failure there stays what its type says; from the save command on, what is written counts.
		SessionContext? session = context as SessionContext;
		bool watched = session?.PauseWatching() ?? false;
		StringBuilder output;
		try
		{
			output = new(await EnterModeAsync(context, save.RunsIn, cancellationToken).ConfigureAwait(false));
		}
		finally
		{
			session?.ResumeWatching(watched);
		}

		LineReply sent = await DescriptorFlows.SendSaveAsync(context, save, command, cancellationToken).ConfigureAwait(false);
		output.Append(sent.Text);

		if (save.LeavesMode)
		{
			output.Append(await ExitConfigAsync(context, cancellationToken).ConfigureAwait(false));
		}

		DescriptorFlows.JudgeSave(context, save, string.IsNullOrWhiteSpace(command) ? save.Command : command, sent.Reply, output.ToString());
		return output.ToString();
	}

	/// <summary>Commits the candidate configuration.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="request">What the caller asks the commit to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model, or cannot honour the request.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line, or the request combines options the commit line cannot carry; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the reply holds no marker of success.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check, which applies nothing.</exception>
	/// <remarks>
	/// <para>
	/// The base implementation builds the commit line from <see cref="CommitSpec"/> and the request before it touches the device, so a request the platform refuses writes nothing. It then enters the
	/// configuration mode, writes the line, reads the reply up to the prompt (or a question it answers), and judges the reply. A vendor class whose commit has options of its own overrides this hook
	/// and runs its own plan through the same engine.
	/// </para>
	/// </remarks>
	protected internal virtual async ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(request);

		return await CommitPlanAsync(context, DescriptorFlows.PlanCommit(Descriptor, request), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Runs a commit plan: enters the configuration mode, writes the commit line, reads the reply, leaves the mode when the plan says so, and judges the reply.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="plan">The plan, built from the descriptor or by the driver itself.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="ArgumentException">
	/// The plan cannot report success: it has no success pattern and <see cref="CommitPlan.EmptyReplyIsSuccess"/> is <see langword="false"/>; <see cref="ArgumentException.ParamName"/> is <c>plan</c>. This method wrote nothing; lines that the
	/// caller sent before it, such as those of a send with <see cref="ConfigOptions.CommitAfter"/>, are on the device and not committed.
	/// </exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the reply holds no marker of success.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply (a question, an error pattern, a success pattern) ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check, which applies nothing.</exception>
	/// <remarks>
	/// <para>
	/// A vendor class whose commit has options of its own builds the plan from them and runs it here, so the sending, the reading, the judging, and the cleaning up after a refusal are written once.
	/// <see cref="CommitAsync(DriverContext, CommitRequest, CancellationToken)"/> is this method after the plan of the descriptor is built. The method is not overridable: a driver builds the plan and the engine runs it. A commit that
	/// the session has to admit first (the write gate is asked about it) is started with <see cref="CommitWithAsync"/>, and a plan is built with <see cref="PlanOf"/> or by the driver itself.
	/// </para>
	/// <para>
	/// A plan needs at least one success pattern, or an empty reply that is a success. The reply is judged only after the commit line is written, so a plan with neither would apply the change and then report it as failed; it is refused
	/// first.
	/// </para>
	/// </remarks>
	protected async ValueTask<string> CommitPlanAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(plan);
		DescriptorFlows.ThrowIfSuccessCannotBeReported(plan);

		// The engine knows which line commits: what it writes before that line (entering the mode) changes nothing, so a failure there stays what its type says. The line itself is counted where it is written.
		SessionContext? session = context as SessionContext;
		bool watched = session?.PauseWatching() ?? false;
		try
		{
			StringBuilder output = new(await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false));

			LineReply sent = await DescriptorFlows.SendCommitAsync(context, plan, cancellationToken).ConfigureAwait(false);
			output.Append(sent.Text);

			string reply = sent.Reply;
			if (plan.LeavesMode)
			{
				string left = await DescriptorFlows.AfterCommitAsync(plan, () => ExitConfigAsync(context, cancellationToken)).ConfigureAwait(false);
				output.Append(left);
				reply += left;
			}

			try
			{
				DescriptorFlows.JudgeCommit(context, plan, reply, output.ToString());
			}
			catch (DeviceConfigException)
			{
				// A refused commit leaves the lines in a candidate that outlives the session; they must not wait there for someone else's commit.
				await TryDiscardRefusedCommitAsync(context, cancellationToken).ConfigureAwait(false);
				throw;
			}

			return output.ToString();
		}
		finally
		{
			session?.ResumeWatching(watched);
		}
	}

	/// <summary>Brings the shell back to a place from which the session can go on, after the device rejected a line of a configuration send.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when there was nothing to leave.</returns>
	/// <exception cref="DeviceModeException">The shell could not be brought back; the session then cannot vouch for where it is.</exception>
	/// <remarks>
	/// <para>
	/// The session calls it when a line was rejected and the send was to leave the configuration mode, and when it refuses a send because the candidate already holds changes. A failure here (any exception) makes
	/// the state of the shell unknown, and the rejection still reaches the caller. The base implementation leaves the configuration mode (<see cref="ExitConfigAsync"/>).
	/// </para>
	/// <para>
	/// A platform without a configuration mode that keeps what a block of lines has collected until the block ends (FortiOS) overrides it to discard the open block: what the lines of a clean send do at their end
	/// is not what a rejected line should leave behind, and <see cref="ExitConfigAsync"/> cannot tell the two apart.
	/// </para>
	/// </remarks>
	protected internal virtual ValueTask<string> LeaveConfigAfterFailureAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return ExitConfigAsync(context, cancellationToken);
	}

	/// <summary>Types what a device needs in front of a command that it takes only in another scope of its command line.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The command that is about to be sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the hook entered a scope, which <see cref="LeaveCommandScopeAsync"/> then leaves; <see langword="false"/> when it wrote nothing that has to be undone.</returns>
	/// <remarks>
	/// The session calls it for every command it sends (a configuration retrieval included), after the write gate admitted the command and not for a dry run. A failure here fails the command before it is sent. The base
	/// implementation enters no scope.
	/// </remarks>
	protected internal virtual ValueTask<bool> EnterCommandScopeAsync(DriverContext context, string command, CancellationToken cancellationToken) => ValueTask.FromResult(false);

	/// <summary>Leaves the scope that <see cref="EnterCommandScopeAsync"/> entered.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// The session calls it after the reply to the command, and after a failure of the command that left the shell at its prompt. It is not called after any other failure, because the session then writes nothing
	/// more. An implementation that cannot confirm that it left fails with an exception that leaves the state of the shell unknown.
	/// </remarks>
	protected internal virtual ValueTask LeaveCommandScopeAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;

	/// <summary>Determines whether the candidate configuration holds no uncommitted change.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> only when the candidate reads as clean.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no way to tell whether its candidate holds changes.</exception>
	/// <remarks>
	/// The base implementation enters the configuration mode when the session is not in it and reads the candidate with <see cref="CommitSpec.CandidateDiffCommand"/> (an empty reply is clean) or, failing that,
	/// with <see cref="CommitSpec.DirtyPattern"/> against the prompt. It fails closed: any text in the reply, an error message included, reads as a candidate that holds changes.
	/// </remarks>
	protected internal virtual async ValueTask<bool> IsCandidateCleanAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (Descriptor.Commit.CandidateDiffCommand is null && Descriptor.Commit.DirtyPattern is null)
		{
			throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' cannot tell whether its candidate configuration holds uncommitted changes.");
		}

		_ = await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false);
		return await DescriptorFlows.CandidateIsCleanAsync(context, cancellationToken).ConfigureAwait(false) is true;
	}

	/// <summary>Discards the uncommitted changes of the candidate configuration and confirms that it is clean again.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the candidate reads as clean after the discard; <see langword="false"/> when it does not or when the platform cannot tell.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no discard command.</exception>
	/// <remarks>
	/// The session calls it after <see cref="IsCandidateCleanAsync"/> found the candidate clean at the start of the send and a line was rejected, so what it discards is what the send itself staged. The base
	/// implementation enters the configuration mode when the session is not in it (a platform that trusts the prompt of a
	/// reply, <see cref="PromptSpec.TrustsReplyPrompt"/>, goes by the last prompt it read) and sends
	/// <see cref="CommitSpec.DiscardCommand"/>. A discard command the device rejects does not throw: the candidate then
	/// still
	/// reads as changed, and the result is <see langword="false"/>.
	/// </remarks>
	protected internal virtual async ValueTask<bool> DiscardAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (string.IsNullOrEmpty(Descriptor.Commit.DiscardCommand))
		{
			throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' cannot discard its candidate configuration.");
		}

		// A platform that trusts the prompt of a reply knows from the last one whether the session is in the mode.
		if (!Descriptor.Prompt.TrustsReplyPrompt || context.Mode != Descriptor.Config?.TargetMode)
		{
			_ = await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false);
		}

		(_, bool? clean) = await DescriptorFlows.DiscardCandidateAsync(context, cancellationToken).ConfigureAwait(false);
		return clean is true;
	}

	/// <summary>Works out how many of the leading lines of a send the device still holds, after the engine cleaned up a rejected line.</summary>
	/// <param name="rejected">The send, the rejected line, and what the cleanup achieved.</param>
	/// <returns>
	/// <see langword="null"/> when the device might hold more or fewer lines than the model says: a discard failed midway, leaving the mode failed, or a commit line was written among the lines;
	/// <c>0</c> for a confirmed discard, and for a candidate that the cleanup dropped (<see cref="RejectModel.DiscardsAll"/> and the mode was left); otherwise the number of lines before the rejected one.
	/// </returns>
	/// <remarks>
	/// The count follows from the candidate model of the descriptor and from what the cleanup did, not from what a driver remembers. A vendor class whose lines take effect in blocks (FortiOS) overrides it and
	/// counts from the lines of the send. A driver in another assembly overrides it the same way, with <see cref="RejectedSend"/> and <see cref="RejectionCleanup"/> as its input.
	/// </remarks>
	protected internal virtual int? RetainedLineCountAfterRejection(RejectedSend rejected)
	{
		ArgumentNullException.ThrowIfNull(rejected);

		if (rejected.DiscardFailed)
		{
			return null;
		}

		// The candidate is gone when the engine discarded it, or when it is private to the session and the engine left the mode; lines a commit line made live are not in it.
		bool discardsAll = Descriptor.Commit.Reject == RejectModel.DiscardsAll;
		if (rejected.DiscardConfirmed || (discardsAll && rejected.Cleanup == RejectionCleanup.Left))
		{
			return rejected.CommitLineSent ? null : 0;
		}

		return discardsAll && rejected.Cleanup == RejectionCleanup.Failed ? null : rejected.Index;
	}

	/// <summary>Runs a commit that the driver built itself under the rules of a session, after the session admitted it.</summary>
	/// <param name="session">The session the commit runs in.</param>
	/// <param name="commit">The commit, which gets the context of the session and returns the output of the commit; <see cref="CommitPlanAsync"/> is what it usually runs.</param>
	/// <param name="comment">The comment of the commit, which the write gate is asked about as the text of the commit, or <see langword="null"/> for a commit without one.</param>
	/// <param name="detail">What the commit asks for beyond its comment, which the write gate is told with it, or <see langword="null"/> for a plain commit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output of the commit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="commit"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>
	/// <para>
	/// The output is redacted on a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>).
	/// </para>
	/// <para>
	/// It differs from <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/> only in who builds the commit: the settle time, the one-at-a-time rule, the judgment of the state of the shell and the question
	/// to the write gate are the same. Every commit that a driver builds starts here, so the write gate is asked at one place. This method supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected static Task<string> CommitWithAsync(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<string>> commit, string? comment, CommitDetail? detail, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(commit);

		return session.CommitWithAsync(commit, comment, detail, cancellationToken);
	}

	/// <summary>Runs an operation that the driver built itself under the rules of a session: one at a time, settled like a mode change, and judged like any other operation.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="session">The session the operation runs in.</param>
	/// <param name="operation">The operation, which gets the context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceUnsupportedException">The output of the session is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) and the result is not text; nothing was sent.</exception>
	/// <remarks>
	/// <para>
	/// A text that the operation returns is redacted on a session whose output is redacted.
	/// </para>
	/// <para>
	/// A failure that comes from the channel poisons the session, and one that the device answered completely does not. Unlike <see cref="CommitWithAsync"/> this method does not ask the write gate of the session: an operation that writes
	/// a configuration or commits is started with the wrapper that admits it, and this one is meant for reads and for the steps that lead to a mode. The session cannot tell which of its writes changes the device, so
	/// from the first write that holds more than white space no failure of the operation is retriable (<see cref="NetTillerException.IsRetriable"/>), and its impact is not <see cref="DeviceStateImpact.None"/> unless the device confirmed that it holds nothing
	/// of what was sent. An Enter alone does not count, and a failure before such a write, while a prompt is found for instance, keeps the values of its type. This method supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected static Task<T> RunDriverAsync<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(operation);

		return session.RunDriverAsync(operation, cancellationToken);
	}

	/// <summary>Fails a read that reached the output limit: a flow never draws a conclusion from truncated text.</summary>
	/// <param name="context">The context of the session, which knows the limit that applied.</param>
	/// <param name="result">The result of a read.</param>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="result"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The read was truncated; the exception names the limit of the session.</exception>
	protected static void RequireComplete(DriverContext context, DriverReadResult result)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(result);

		DescriptorFlows.RequireComplete(context, result);
	}

	/// <summary>Builds a plan from the commit part of a descriptor: the parts that depend on the request are arguments, the rest is the description's.</summary>
	/// <param name="spec">The commit part of the descriptor, which says whether the engine probes the prompt first and leaves the mode after the line.</param>
	/// <param name="line">The commit line.</param>
	/// <param name="variant">What kind of commit the line is.</param>
	/// <param name="timeout">The wait for each reply.</param>
	/// <param name="successPatterns">The markers of success.</param>
	/// <param name="emptyReplyIsSuccess">Whether an empty reply is a success.</param>
	/// <param name="questions">The questions the commit may ask.</param>
	/// <returns>The plan. Nothing has been sent.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="spec"/>, <paramref name="line"/>, <paramref name="successPatterns"/> or <paramref name="questions"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero or negative (see <see cref="CommitPlan.Timeout"/>).</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is blank or not one line of printable text (see <see cref="CommitPlan.Line"/>), or a success pattern or a question cannot be used (see <see cref="CommitPlan.SuccessPatterns"/> and <see cref="CommitPlan.Questions"/>).</exception>
	/// <remarks>A plan with no success pattern and <paramref name="emptyReplyIsSuccess"/> <see langword="false"/> is built, and <see cref="CommitPlanAsync"/> refuses it.</remarks>
	protected static CommitPlan PlanOf(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions)
	{
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(successPatterns);
		ArgumentNullException.ThrowIfNull(questions);

		return DescriptorFlows.PlanOf(spec, line, variant, timeout, successPatterns, emptyReplyIsSuccess, questions);
	}

	/// <summary>Converts a wait to what a read takes: zero means without a limit.</summary>
	/// <param name="timeout">The wait; zero means without a limit.</param>
	/// <returns>A positive time budget.</returns>
	protected static TimeSpan ReadBudget(TimeSpan timeout) => DescriptorFlows.ReadBudget(timeout);

	/// <summary>Runs the setup steps of the platform, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the last step is done.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <remarks>The steps are run exactly as the base implementation of <see cref="PrepareAsync"/> runs them: the echo, the reply, the settle, and the search for the prompt after a step that asks for it.</remarks>
	protected static ValueTask RunSetupAsync(DriverContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.RunSetupAsync(context, cancellationToken);
	}

	/// <summary>Runs setup steps that a platform keeps beside the list of its descriptor, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="steps">The steps.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the last step is done.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="steps"/> is <see langword="null"/>.</exception>
	/// <remarks>The steps are run exactly as the steps of <see cref="PlatformDescriptor.Setup"/> are. A platform whose preparation needs a step where the list cannot put it keeps the step as data of its own and runs it here.</remarks>
	protected static ValueTask RunStepsAsync(DriverContext context, IReadOnlyList<SetupStep> steps, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(steps);

		return DescriptorFlows.RunStepsAsync(context, steps, cancellationToken);
	}

	/// <summary>Pairs the read pattern of each question with the question, so that the pattern a read matched leads back to the question it asked.</summary>
	/// <typeparam name="T">The kind of question.</typeparam>
	/// <param name="questions">The questions, in the order their patterns are tried: where two wordings match at the same place, the read takes the one listed first.</param>
	/// <param name="patternOf">Gives the regular expression of a question and the options it is evaluated with.</param>
	/// <param name="settle">The quiet period after a match of the patterns, or <see langword="null"/> for the settle time of the read.</param>
	/// <returns>The questions by their patterns. The patterns are compared by reference and enumerate in the order of <paramref name="questions"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="questions"/> or <paramref name="patternOf"/> is <see langword="null"/>.</exception>
	protected static Dictionary<ReadPattern, T> QuestionMap<T>(IEnumerable<T> questions, Func<T, (string Pattern, RegexOptions Options)> patternOf, TimeSpan? settle = null)
	{
		ArgumentNullException.ThrowIfNull(questions);
		ArgumentNullException.ThrowIfNull(patternOf);

		return DescriptorFlows.QuestionMap(questions, patternOf, settle);
	}

	/// <summary>Creates the read of the echo of a line that was just written.</summary>
	/// <param name="line">The line.</param>
	/// <param name="timeout">The time the echo may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>A request that ends at the text of the line and does not settle.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	protected static DriverRead EchoOf(string line, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(line);

		return DescriptorFlows.EchoOf(line, timeout);
	}

	/// <summary>Enters the privileged (enable) mode with a failure message of the driver's own.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="failureMessage">The message of the exception thrown when the mode was not reached.</param>
	/// <param name="probeAfter">
	/// <see langword="true"/> to find the base prompt again when the platform asks for it and to look at the prompt once more at the end of the flow; <see langword="false"/> when the prompt that ended the last read is the answer
	/// (a platform that takes the mode from the prompt that ends a reply), so nothing is rebased or probed and the mode is the one the context holds.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was already privileged or the platform has no privileged mode.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="failureMessage"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceModeException">The session is not privileged after the flow.</exception>
	/// <remarks>The base implementation of <see cref="EnterEnableAsync(DriverContext, string?, CancellationToken)"/> is this flow with <see cref="EnableFailureMessage"/>.</remarks>
	protected static ValueTask<string> EnterEnableAsync(DriverContext context, string? command, string failureMessage, bool probeAfter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(failureMessage);

		return DescriptorFlows.EnterEnableAsync(context, command, failureMessage, probeAfter, cancellationToken);
	}

	/// <summary>Determines whether a mode is one in which the session has privileges: the privileged mode, or a configuration mode entered from it.</summary>
	/// <param name="mode">The mode.</param>
	/// <returns><see langword="true"/> for the privileged, configuration, and candidate modes.</returns>
	protected static bool IsPrivileged(PlatformMode mode) => DescriptorFlows.IsPrivileged(mode);

	/// <summary>Writes one line and reads its reply.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="stops">The patterns, besides the prompt of the platform, that end the read of the reply, in priority order.</param>
	/// <param name="timeout">The time the reply may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <param name="forceEcho">Whether the echo is read although the connection turned the verification of the echo off: a verdict that rests on an empty reply needs the reply to start where this line's reply starts.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns everything that arrived, in order: the echo, the reply, and the prompt that ended the read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="line"/> or <paramref name="stops"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before the end of the reply.</exception>
	protected static async ValueTask<string> SendLineAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool forceEcho = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(stops);

		LineReply sent = await DescriptorFlows.SendLineAsync(context, line, stops, timeout, cancellationToken, forceEcho).ConfigureAwait(false);
		return sent.Text;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Discarding the lines of a refused commit is best effort; the refusal is the failure that must reach the caller.")]
	private async ValueTask TryDiscardRefusedCommitAsync(DriverContext context, CancellationToken cancellationToken)
	{
		if (Descriptor.Commit is not { Lifetime: CandidateLifetime.Persistent, DiscardCommand.Length: > 0 })
		{
			return;
		}

		try
		{
			_ = await DiscardAsync(context, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			NetTillerLog.IgnoredFailure(context.Logger, ex, Descriptor.Name);
		}
	}

	private ValueTask<string> EnterModeAsync(DriverContext context, PlatformMode? mode, CancellationToken cancellationToken) => mode switch
	{
		PlatformMode.Enable => EnterEnableAsync(context, null, cancellationToken),
		PlatformMode.Config or PlatformMode.Candidate => EnterConfigAsync(context, null, cancellationToken),
		_ => ValueTask.FromResult(string.Empty),
	};

	/// <summary>Leaves the device in the state the session found it in and ends the session on the device.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// The session calls it from its close, only while the state of the shell is known. The base implementation leaves a mode the session itself did not log in to (best effort: a failure there
	/// never prevents the logout) and writes the logout command of the descriptor.
	/// </remarks>
	protected internal virtual ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.CleanupAsync(context, cancellationToken);
	}
}
