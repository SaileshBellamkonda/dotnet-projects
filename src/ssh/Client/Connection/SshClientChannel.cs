// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A channel a client opened, with where the end of its program is kept.</summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6.10.</remarks>
internal sealed class SshClientChannel(ISshConnection connection, ISshChannel inner, SshExitReport report, SshClientAudit audit, SshClientGate gate)
	: ISshChannel, ISshSessionExitSource, ISshClientMiddlewareSlot
{
	private Action? _disposed;

	// What the server gave this channel, which a command or shell on it is told to the middleware with.
	private SshTerminalRequest? _terminal;

	public SshSessionExit? ProgramExit => report.Exit;

	public string? ClientName => gate.ClientName;

	public SshClientIdentity Identity => gate.Identity;

	public SshMiddlewareItems Items => gate.Items;

	public ValueTask<TResult> PassAsync<TContext, TResult>(
		Func<TContext> context,
		Func<CancellationToken, ValueTask<TResult>> operation,
		Func<SshAuditEvent> denied,
		Func<string?, SshException> refusal,
		CancellationToken cancellationToken = default)
		where TContext : SshClientContext =>
		gate.PassAsync(context, operation, denied, refusal, cancellationToken);

	public ISshConnection Connection => connection;

	public string ChannelType => inner.ChannelType;

	public ReadOnlyMemory<byte> PeerData => inner.PeerData;

	public Task Closed => inner.Closed;

	public Stream Stream => inner.Stream;

	public Stream GetExtendedDataStream(uint dataType) => inner.GetExtendedDataStream(dataType);

	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		// The requests that start something on the server are what is judged and recorded.
		if (inner.ChannelType != SshChannelTypes.SESSION)
		{
			return await inner.SendRequestAsync(request, cancellationToken).ConfigureAwait(false);
		}

		bool succeeded = await gate.StartAsync(
			request,
			_terminal,
			async token =>
			{
				await RecordAsync(request, token).ConfigureAwait(false);

				return await inner.SendRequestAsync(request, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);

		if (succeeded && request.Name == SshSessionRequestNames.PSEUDO_TERMINAL)
		{
			_terminal = Terminal(request);
		}

		return succeeded;
	}

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

	/// <summary>Says what is told when the holder disposes the channel.</summary>
	public void OnDisposed(Action disposed) => _disposed = disposed;

	private ValueTask RecordAsync(SshRequest request, CancellationToken cancellationToken) => request.Name switch
	{
		SshSessionRequestNames.EXEC =>
			audit.DemandAsync(SshAuditEventTypes.COMMAND, action: null, audit.Stored(SshSessionRequests.ParseCommand(request)), cancellationToken),
		SshSessionRequestNames.SHELL =>
			audit.DemandAsync(SshAuditEventTypes.COMMAND, SshSessionRequestNames.SHELL, target: null, cancellationToken),
		SshSessionRequestNames.SUBSYSTEM =>
			audit.DemandAsync(SshAuditEventTypes.SUBSYSTEM, action: null, SshSessionRequests.ParseSubsystem(request), cancellationToken),
		_ => ValueTask.CompletedTask,
	};

	// A request the server took and this side cannot read describes no terminal.
	private static SshTerminalRequest? Terminal(SshRequest request)
	{
		try
		{
			return SshSessionRequests.ParsePseudoTerminal(request);
		}
		catch (SshException)
		{
			return null;
		}
	}

	public async ValueTask DisposeAsync()
	{
		await inner.DisposeAsync().ConfigureAwait(false);
		_disposed?.Invoke();
	}
}
