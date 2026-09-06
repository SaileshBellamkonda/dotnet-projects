// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <content>The transfer of a file.</content>
internal sealed partial class NetTillerClient
{
	private readonly IReadOnlyList<IDeviceCapabilityProvider<IFileTransferProvider>> _fileTransferProviders;

	// Set once the note about a second full session (a session factory without file connections) was logged: one note per client, not one per transfer.
	private int _secondSessionFallbackLogged;

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// A request that can never succeed fails before the credentials are looked up, a slot is taken, or a connection is opened (<see cref="FileTransferPlan.Create"/>): the request has the wrong shape, the device
	/// is reached over a session protocol that has no file channel (its descriptor says so, as the Telnet one does; this is
	/// the refusal of the transfer itself, so it does not depend on whether the transport is switched on), the platform has
	/// no file transfer (its descriptor names no command set that the driver registry holds), the
	/// remote path is not allowed, or the local path is outside <see cref="NetTillerOptions.FileTransferRoot"/>, a missing source, or a destination whose directory is missing.
	/// </para>
	/// <para>
	/// A transfer needs a shell, for the commands that check, stage, verify and move, and a file channel, for the bytes. On a platform that accepts further channels on the connection of the shell
	/// (<see cref="PlatformDescriptor.SupportsMultipleChannels"/>) the file channel is an exec channel of that connection, so the transfer holds one slot of the device. On a platform that does not, the client
	/// takes two slots together (or none) and opens a second connection for the file channel. When <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> is smaller than that, the transfer runs with the
	/// slots there are and the second connection is not counted. The whole transfer after the connection is bounded by <see cref="NetTillerOptions.FileTransferTimeout"/>, and the wait for the first answer of the device
	/// to the command that starts the copy by <see cref="NetTillerOptions.FileTransferStartTimeout"/>.
	/// </para>
	/// <para>
	/// An upload is asked of the session write gate (<see cref="ISessionWriteGate"/>) once, as the first step of the call, before the approval hooks are asked, and before a lease is taken or a connection is opened, with a write of the kind
	/// <see cref="WriteKind.FileTransfer"/> whose text is the direction and the path of the file: the file system of the plan joined to the remote path when the plan names one, else the remote path as given. A refusal fails the call with the fixed text of the gate and is
	/// audited as denied, and no hook has been asked about the call; nothing is opened, staged or changed on the device. A refusal leaves the call un-admitted, so a filter that runs it again has the gate asked again. A download is never asked
	/// about, and the commands that a transfer issues stay the engine's own text.
	/// </para>
	/// </remarks>
	public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		FileTransferPlan.ValidateShape(request);
		ResolvedDevice device = ResolveAndCheck(target);
		FileTransferPlan plan = FileTransferPlan.Create(request, device, _registry.Resolve(device.DeviceType).Platform, _registry, _options.FileTransferRoot);

		DeviceOperationContext context = CreateContext(DeviceOperationKind.TransferFile, target, device, commandCount: 0);
		return RunTransferAsync(context, target, device, plan, cancellationToken);
	}

	private async Task<FileTransferResult> RunTransferAsync(DeviceOperationContext context, DeviceTarget target, ResolvedDevice device, FileTransferPlan plan, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);
		if (connection.WriteGate is { } gate && SessionWriteGates.IsMutation(plan.Request))
		{
			// The approval filter asks this question before its first hook, so an approver is never asked about an upload that the gate refuses; a refusal still passes through the audit filter, which records the call as denied. A client without an
			// approval filter has the operation ask it when it starts.
			context.RequireAdmission(token => AdmitTransferAsync(context, device, gate, plan, token));
		}

		return await _pipeline.RunAsync<FileTransferResult>(
			context,
			token => new ValueTask<FileTransferResult>(OpenAndTransferAsync(context, device, connection, plan, token)),
			cancellationToken).ConfigureAwait(false);
	}

	private async Task<FileTransferResult> OpenAndTransferAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, FileTransferPlan plan, CancellationToken cancellationToken)
	{
		await context.AdmitAsync(cancellationToken).ConfigureAwait(false);
		(DeviceLease lease, DeviceSession shell, DeviceFileConnection? fileConnection) = await AcquireForTransferAsync(context, device, connection, plan.NeedsOwnConnection, cancellationToken).ConfigureAwait(false);
		try
		{
			FileTransferEnvironment environment = new() { Time = _timeProvider, TransferTimeout = _options.FileTransferTimeout, StartTimeout = _options.FileTransferStartTimeout, Logger = _logger };
			return await RunOnSessionAsync(
				shell,
				connection,
				context,
				enable: true,
				async (session, token) =>
				{
					IFileTransferProvider provider = fileConnection is null
						? await FileTransferProviders.ResolveAsync(_fileTransferProviders, session, token).ConfigureAwait(false)
						: await FileTransferProviders.ResolveAsync(_fileTransferProviders, fileConnection, token).ConfigureAwait(false);
					return await FileTransferService.TransferAsync(session, provider, plan, environment, token).ConfigureAwait(false);
				},
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			try
			{
				if (fileConnection is not null)
				{
					await CloseFileConnectionAsync(fileConnection, device.DeviceType).ConfigureAwait(false);
				}
			}
			finally
			{
				await ReleaseAsync(lease, shell, device.DeviceType).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Asks the session write gate about the request of an upload, once, before the approval hooks are asked and before the transfer takes a lease or opens a connection, and refuses the transfer when the gate does not allow it.</summary>
	/// <param name="context">The context of the call, on which a refusal leaves its reason code so that the audit records the call as denied.</param>
	/// <param name="device">The device the call was resolved to.</param>
	/// <param name="gate">The gate of the container, as the options of the connection carry it (<see cref="DeviceConnectionOptions.WriteGate"/>).</param>
	/// <param name="plan">The plan of the transfer, which holds the request and the file system and the path that the question names.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the gate allowed the request.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the request, threw, or answered nothing; nothing was opened, taken or written, and the message is the fixed text of every refusal by the gate.</exception>
	/// <exception cref="OperationCanceledException">The caller canceled while the gate was asked; nothing was opened, taken or written.</exception>
	/// <remarks>
	/// <para>
	/// The question is the whole request: the upload, the move of a staged upload into place and the deletes that clean up are steps of it, and the commands that carry them stay the engine's own text, so the gate is not asked again.
	/// The text of the question is the direction and the path of the file, the file system of the plan joined to the remote
	/// path when the plan names one and else the remote path as given (<see cref="SessionWriteGates.WriteOf"/>), never the
	/// local path or the content. A download only reads the device and is never asked about,
	/// and the caller of this method asks it only for an upload when the container has a gate.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The wait for the gate ends at the cancellation of the caller even when the gate ignores its token.</para>
	/// </remarks>
	private static async ValueTask AdmitTransferAsync(DeviceOperationContext context, ResolvedDevice device, ISessionWriteGate gate, FileTransferPlan plan, CancellationToken cancellationToken)
	{
		CommandPolicyDecision decision = await SessionWriteGates.AskAsync(gate, SessionWriteGates.RequestOf([SessionWriteGates.WriteOf(plan)], device.DeviceType, context), cancellationToken).ConfigureAwait(false);
		if (!decision.Allowed)
		{
			context.NoteDenial(decision.ReasonCode);
			throw SessionWriteGates.Refusal(decision, earlierLinesWritten: false);
		}
	}

	/// <summary>Takes the slots of a transfer and opens its sessions, as one connect operation of the telemetry.</summary>
	/// <remarks>One slot and one session for a platform that carries the file channel on the connection of the shell; two
	/// slots, granted together, a session and a connection without a shell for one that does not. Each connect is one
	/// attempt of its own for the connection guards: the shell, then the file channel.</remarks>
	private async Task<(DeviceLease Lease, DeviceSession Shell, DeviceFileConnection? FileConnection)> AcquireForTransferAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, bool needsOwnConnection, CancellationToken cancellationToken)
	{
		using NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Connect, ConnectContext(device), _logger);
		int wanted = needsOwnConnection ? 2 : 1;
		DeviceLease? lease = null;
		DeviceSession? shell = null;
		try
		{
			lease = await AcquireLeaseAsync(DeviceOperationKind.TransferFile, device, wanted, leaseTtl: null, cancellationToken).ConfigureAwait(false);
			if (lease.Slots < wanted && _logger is not null)
			{
				FileTransferLog.SecondConnectionNotCounted(_logger, device.Host, device.Port, _options.MaxConcurrentSessionsPerDevice);
			}

			shell = await ConnectOnceAsync(context, device, connection, ConnectionPurpose.Session, token => ConnectSessionAsync(connection, token), cancellationToken).ConfigureAwait(false);
			_telemetry.SessionOpened(device.DeviceType);
			DeviceFileConnection? fileConnection = null;
			if (needsOwnConnection)
			{
				fileConnection = await OpenFileConnectionAsync(context, device, connection, cancellationToken).ConfigureAwait(false);
				_telemetry.SessionOpened(device.DeviceType);
			}

			scope.Succeeded();
			return (lease, shell, fileConnection);
		}
		catch (Exception ex)
		{
			scope.Failed(ex, _failureClassifier);
			if (shell is not null)
			{
				await ReleaseAsync(lease!, shell, device.DeviceType).ConfigureAwait(false);
			}
			else if (lease is not null)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}
	}

	/// <summary>Opens the connection of the file channel: authenticated like a session and without a shell, so the exec channel is the only one it carries; a session factory that cannot do it opens a session.</summary>
	/// <remarks>The session is a fallback for a platform that accepts one channel per connection, where the shell of that session can take the only channel; the first time it is used, the client says so at Warning level.</remarks>
	private async Task<DeviceFileConnection> OpenFileConnectionAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, CancellationToken cancellationToken)
	{
		if (_sessions is IDeviceFileConnectionFactory files)
		{
			return await ConnectOnceAsync(context, device, connection, ConnectionPurpose.FileChannel, token => files.ConnectFileChannelAsync(connection, token), cancellationToken).ConfigureAwait(false);
		}

		LogSecondSessionFallbackOnce();
		return DeviceFileConnection.ForSession(await ConnectOnceAsync(context, device, connection, ConnectionPurpose.FileChannel, token => ConnectSessionAsync(connection, token), cancellationToken).ConfigureAwait(false));
	}

	private void LogSecondSessionFallbackOnce()
	{
		if (_logger is not null && Interlocked.CompareExchange(ref _secondSessionFallbackLogged, 1, 0) == 0)
		{
			FileTransferLog.SecondSessionFallback(_logger);
		}
	}

	private async ValueTask CloseFileConnectionAsync(DeviceFileConnection fileConnection, string deviceType)
	{
		try
		{
			await fileConnection.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			_telemetry.SessionClosed(deviceType);
		}
	}
}
