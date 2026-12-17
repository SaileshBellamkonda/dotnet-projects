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
public abstract partial class DeviceDriver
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
	/// the descriptor that apply to a configuration line; empty when the platform has no rejection text that can be bound reliably (<c>linux</c>: a shell's replies vary too much). A configuration send
	/// with lines to a platform where this is empty is refused unless the caller passes <see cref="ConfigOptions.ErrorPattern"/>, a pattern or an explicit empty string.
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
}
