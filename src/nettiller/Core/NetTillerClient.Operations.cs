// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

internal sealed partial class NetTillerClient
{
	/// <summary>Asks the command policies about a request of one command, and makes sure that a request that a policy wants approved has an approval hook to ask.</summary>
	/// <param name="context">The operation context of the call.</param>
	/// <param name="command">The command.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when the request may go on.</returns>
	private DeviceUnsupportedException? Judge(DeviceOperationContext context, string command) =>
		CommandPolicyEnforcer.Check(_commandPolicies, context, command) ?? CommandPolicyEnforcer.CheckApprovalPath(context, _approvalAvailable);

	/// <summary>Asks the command policies about a request of several commands or lines, and makes sure that a request that a policy wants approved has an approval hook to ask.</summary>
	/// <param name="context">The operation context of the call.</param>
	/// <param name="commands">The commands or configuration lines, which the preflight has found to be single lines.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when the request may go on.</returns>
	private DeviceUnsupportedException? Judge(DeviceOperationContext context, IReadOnlyList<string> commands) =>
		CommandPolicyEnforcer.Check(_commandPolicies, context, commands) ?? CommandPolicyEnforcer.CheckApprovalPath(context, _approvalAvailable);

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(command);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfCommandInvalid(command);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendCommand, target, device, commandCount: 1, isDryRun: options?.DryRun ?? false);
		if (Judge(context, command) is { } denial)
		{
			return RefuseAsync<CommandResult>(context, denial);
		}

		return RunAsync(context, target, device, enable: true, (session, token) => session.SendCommandAsync(command, options, token), cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// Sends every command, in order, over one session. A command that throws (a timeout, a lost connection, a refused line) ends the batch with that exception; the results of the commands that ran are not
	/// returned in that case. A command whose reply holds a text of <see cref="CommandOptions.FailedWhenContains"/> does not throw: its result has <see cref="CommandResult.Failed"/> set, and the batch goes on unless
	/// <see cref="CommandOptions.StopOnFailed"/> is set, which ends it after that result and returns the results of the commands that ran, the failed one last.
	/// </para>
	/// <para>No connection is made for an empty list.</para>
	/// <para>The client copies the list when the call starts: the checks, the command policies and the send all use the copy, so a change that the caller makes to its list after that, while an approval hook is still deciding for instance, has no effect.</para>
	/// <para>
	/// A command that the session write gate refuses ends the batch with a <see cref="DeviceUnsupportedException"/>, and what the exception says of the device follows what ran before it: the first command leaves the device untouched
	/// (<see cref="DeviceStateImpact.None"/>), while a command that is refused after earlier commands ran reports <see cref="DeviceStateImpact.Unknown"/>, because the engine cannot tell whether a command that ran changed the device. A dry run sends
	/// nothing, so it always reports <see cref="DeviceStateImpact.None"/>. The session is kept (a pooled one goes back to the pool) as it is after a refusal of the first command.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.DryRun"/> every command of the batch is planned and none is sent: the policies judge the commands as they do for a send, the session still opens (a lease, the login, enable mode when a secret is
	/// configured), and each result is the planned one (<see cref="CommandResult.IsDryRun"/>, <see cref="CommandResult.PlannedText"/>).
	/// </para>
	/// </remarks>
	public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(commands);
		cancellationToken.ThrowIfCancellationRequested();

		// The call works on a copy of the list that it takes now: the checks, the policies and the send all see this copy, so a caller that changes its own list while a hook holds the approval changes nothing that is sent.
		IReadOnlyList<string> snapshot = [.. commands];

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfCommandsInvalid(snapshot);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendCommands, target, device, snapshot.Count, isDryRun: options?.DryRun ?? false);
		if (Judge(context, snapshot) is { } denial)
		{
			return RefuseAsync<IReadOnlyList<CommandResult>>(context, denial);
		}

		if (snapshot.Count == 0)
		{
			return Task.FromResult<IReadOnlyList<CommandResult>>([]);
		}

		return RunAsync<IReadOnlyList<CommandResult>>(
			context,
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				bool stopOnFailed = options?.StopOnFailed ?? false;
				List<CommandResult> results = new(snapshot.Count);
				foreach (string command in snapshot)
				{
					// The session notes the commands it sends, so a gate that refuses a later command of the batch reports that the earlier ones may have changed the device, and not that it is untouched.
					CommandResult result;
					try
					{
						result = await session.SendCommandAsync(command, options, token).ConfigureAwait(false);
					}
					catch (NetTillerException failure) when (session.HasSentChanges)
					{
						// The commands before this one ran, so a failure of it, before its own write too, is not one to repeat the batch after.
						failure.MarkAfterChange();
						throw;
					}

					results.Add(result);

					if (stopOnFailed && result.Failed)
					{
						break;
					}
				}

				return results;
			},
			cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A request that can never succeed fails before the credentials are looked up, a slot is taken, or a connection is opened: a line that is not one line of printable text is refused for every device type,
	/// and the driver of the device type then refuses what its platform cannot do (<see cref="Preflight.ThrowIfConfigWouldNotPersist"/>): a change that would be lost or left inactive for want of a commit, an
	/// unusable commit comment, a save the platform does not have. The command policies (<see cref="ICommandPolicy"/>) then judge the text that is typed to the device: the lines, preceded by the <see cref="ConfigOptions.ConfigModeCommand"/> that the
	/// caller chose when the send enters configuration mode (<see cref="ConfigOptions.EnterConfigMode"/>); the command that the platform itself uses to enter configuration mode is not the caller's and is not shown. The send itself runs on one
	/// session: it enters enable mode when a secret is configured, then <see cref="DeviceSession.SendConfigAsync"/>. With <see cref="ConfigOptions.DryRun"/> the same checks and policies apply, the session still opens, and the send ends
	/// before configuration mode is entered: the result lists the planned lines (<see cref="ConfigResult.IsDryRun"/>, <see cref="ConfigResult.PlannedLines"/>) and nothing is written, committed or saved. The client copies the list of lines when the call
	/// starts: the checks, the command policies and the send all use the copy, so a change that the caller makes to its list after that, while an approval hook is still deciding for instance, has no effect.
	/// </remarks>
	public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(commands);
		cancellationToken.ThrowIfCancellationRequested();

		// The call works on a copy of the lines that it takes now: the checks, the policies and the send all see this copy, so a caller that changes its own list while a hook holds the approval changes nothing that is sent.
		IReadOnlyList<string> snapshot = [.. commands];
		ConfigOptions effective = options ?? new ConfigOptions();

		// A line that is not one line of printable text is refused whatever the device type is (an unknown one included), before anything is opened.
		CommandText.ThrowIfInvalidConfigInput(snapshot, effective);

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfConfigWouldNotPersist(_registry.Resolve(device.DeviceType), device.DeviceType, snapshot, effective);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendConfig, target, device, snapshot.Count, isDryRun: effective.DryRun);
		if (Judge(context, TextTypedBy(snapshot, effective)) is { } denial)
		{
			return RefuseAsync<ConfigResult>(context, denial);
		}

		return RunAsync(context, target, device, enable: true, (session, token) => session.SendConfigAsync(snapshot, options, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) =>
		GetConfigCoreAsync(target, source, options: null, cancellationToken);

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		return GetConfigCoreAsync(target, source, options, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Configuration problems throw. Everything that goes wrong while connecting (network, authentication, host key, a busy device, no prompt) is reported with
	/// <see cref="DeviceProbeResult.Connected"/> set to <see langword="false"/>, <see cref="DeviceProbeResult.Error"/> and <see cref="DeviceProbeResult.ErrorKind"/>; a rejected host key also reports the
	/// fingerprint the device presented. A probe does not enter enable mode.
	/// </remarks>
	public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		// What can never succeed is refused here, by the call itself, before a task is returned.
		ResolvedDevice device = ResolveAndCheck(target);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.TestConnection, target, device, commandCount: 0);
		return TestConnectionCoreAsync(target, device, context, cancellationToken);
	}

	// The probe of a target that has passed the checks of TestConnectionAsync.
	private async Task<DeviceProbeResult> TestConnectionCoreAsync(DeviceTarget target, ResolvedDevice device, DeviceOperationContext context, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);
		long start = _timeProvider.GetTimestamp();

		// The failure of the probe travels through the filters as the exception it is, so that they and the telemetry see it; only an exception that the probe itself raised is turned into data here.
		Exception? probeFailure = null;
		try
		{
			return await _pipeline.RunAsync<DeviceProbeResult>(
				context,
				async token =>
				{
					try
					{
						return await ProbeAsync(context, device, connection, start, token).ConfigureAwait(false);
					}
					catch (Exception ex) when (IsProbeFailure(ex))
					{
						probeFailure = ex;
						throw;
					}
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (probeFailure is not null && ReferenceEquals(ex, probeFailure))
		{
			DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(ex);
			DeviceHostKeyException? hostKey = ex as DeviceHostKeyException;
			if (_logger is not null)
			{
				NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(device.DeviceType), connected: false, NetTillerTagValues.OutcomeOf(ex));
			}

			return new DeviceProbeResult
			{
				Connected = false,
				Host = device.Host,
				Port = device.Port,
				DeviceType = device.DeviceType,
				HostKeyName = hostKey?.HostKeyName,
				HostKeyFingerprintSha256 = hostKey?.PresentedFingerprintSha256,
				Error = diagnostic.Message ?? $"The connection failed ({diagnostic.ExceptionType}).",
				ErrorKind = ex.GetType().Name,
				Duration = _timeProvider.GetElapsedTime(start),
			};
		}
	}

	/// <inheritdoc/>
	public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(operation);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		return RunAsync<T>(
			CreateContext(DeviceOperationKind.Execute, target, device, commandCount: 0),
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				try
				{
					return await operation(session, token).ConfigureAwait(false);
				}
				catch (NetTillerException failure) when (session.HasSentChanges)
				{
					// The operation is the caller's own, so what it sent may have changed the device: no failure of it is one to repeat it after.
					failure.MarkAfterChange();
					throw;
				}
			},
			cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The session is a generic one (the transport follows the session protocol of the credential domain, as for every device type), and the detector runs
	/// on it (<see cref="IDeviceTypeDetector"/>). The device type of the target, or of the options, is only a hint for the detector when it is registered, and is ignored otherwise: detection does not fail for a device type
	/// it was not asked to trust. The enable mode is not entered. The session sends the Enter sequence of the target when it has one, otherwise the one that the hinted device type would send, so a router that does not take a line feed is detected when the
	/// target names it or the hint names its type; with neither, the generic driver sends a line feed.
	/// </remarks>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, DeviceTypeDetectionOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		string? hint = string.IsNullOrWhiteSpace(target.DeviceType) ? _options.DeviceType : target.DeviceType;
		DeviceTarget probe = target with { DeviceType = GENERIC, EnterSequence = DetectionEnterSequence(target, hint) };
		DeviceTypeDetectionOptions effective = options ?? new DeviceTypeDetectionOptions();

		ResolvedDevice device = ResolveAndCheck(probe);
		return RunAsync(CreateContext(DeviceOperationKind.DetectDeviceType, probe, device, commandCount: 0), probe, device, enable: false, (session, token) => _detector.DetectAsync(session, hint, effective, token), cancellationToken);
	}

	// The Enter key of the probe session, which is a generic one: the setting of the target, else what the hinted device type would send (its settings of the domain, then its driver), else nothing, and the generic driver decides.
	private string? DetectionEnterSequence(DeviceTarget target, string? hint)
	{
		if (target.EnterSequence is not null || string.IsNullOrWhiteSpace(hint))
		{
			return target.EnterSequence;
		}

		return _resolver.ResolveEnterSequence(null, hint) ?? (_registry.TryGetPlatform(hint, out PlatformDescriptor? platform) ? platform.Terminal.EnterSequence : null);
	}

	/// <summary>Reads a configuration and builds its snapshot.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">The configuration to read.</param>
	/// <param name="options">The retrieval options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The snapshot.</returns>
	/// <remarks>
	/// A request that can never succeed fails before the credentials are looked up, a slot is taken, or a connection is opened: a keyed hash without a usable key, and a source the platform has no command for when
	/// the caller names none (<see cref="ConfigRetrievalPreflight"/>). A session protocol whose descriptor skips the preflight (<see cref="TransportDescriptor.SkipsConfigPreflight"/>) is left to its transport, which refuses the read or
	/// connects: its refusal is the more useful message and does not depend on the platform, but the options are still
	/// checked, so a keyed hash without a usable key fails before any connection for such a protocol too. The read runs on
	/// one session, with the enable mode entered when a secret is configured, and the snapshot is built from the text
	/// exactly as the device printed it
	/// (<see cref="ConfigSnapshotBuilder"/>).
	/// </remarks>
	private Task<ConfigSnapshot> GetConfigCoreAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions? options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		if (device.Transport is { SkipsConfigPreflight: true })
		{
			options?.ThrowIfHashKeyInvalid();
		}
		else
		{
			ConfigRetrievalPreflight.ThrowIfNotRetrievable(_registry.Resolve(device.DeviceType), device.DeviceType, source, options);
		}

		DeviceOperationContext context = CreateContext(DeviceOperationKind.GetConfig, target, device, commandCount: 1);

		// The command that the caller chose for the read is a command like any other; the built-in command of a platform is not the caller's and is not shown to the policy.
		if (options?.Command is { } readCommand && Judge(context, readCommand) is { } denial)
		{
			return RefuseAsync<ConfigSnapshot>(context, denial);
		}

		return RunAsync(
			context,
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				// The text as the device printed it, whatever the session redacts: the hash is made from it, and the snapshot is redacted by its own switch.
				string text = await session.ReadConfigAsync(source, options, token).ConfigureAwait(false);
				return ConfigSnapshotBuilder.Create(text, source, session.DeviceType, _redactConfigSecrets, secretLinePatterns: null, options, _normalizer, _redaction.Redact);
			},
			cancellationToken);
	}

	// The text a configuration send types to the device, as far as the caller chose it: the command that enters configuration mode comes first, and the session types it only when it enters configuration mode and the command is not empty.
	private static IReadOnlyList<string> TextTypedBy(IReadOnlyList<string> commands, ConfigOptions options) =>
		options is { EnterConfigMode: true, ConfigModeCommand: { Length: > 0 } configModeCommand } ? [configModeCommand, .. commands] : commands;

	private static bool IsProbeFailure(Exception exception) => exception is
		(DeviceConnectionException or DeviceBusyException or DeviceReadException or DevicePromptNotFoundException or DeviceModeException)
		or IOException or SocketException;
}
