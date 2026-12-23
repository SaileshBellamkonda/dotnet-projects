// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A channel a client opened, with where the end of its program is kept.</summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6.10.</remarks>
internal sealed class SshClientChannel(ISshConnection connection, ISshChannel inner, SshExitReport report, SshClientAudit audit) : ISshChannel, ISshSessionExitSource
{
	private Action? _disposed;

	public SshSessionExit? ProgramExit => report.Exit;

	public ISshConnection Connection => connection;

	public string ChannelType => inner.ChannelType;

	public ReadOnlyMemory<byte> PeerData => inner.PeerData;

	public Task Closed => inner.Closed;

	public Stream Stream => inner.Stream;

	public Stream GetExtendedDataStream(uint dataType) => inner.GetExtendedDataStream(dataType);

	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		// The requests that start something on the server are what is recorded.
		if (inner.ChannelType == SshChannelTypes.SESSION)
		{
			await RecordAsync(request, cancellationToken).ConfigureAwait(false);
		}

		return await inner.SendRequestAsync(request, cancellationToken).ConfigureAwait(false);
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

	public async ValueTask DisposeAsync()
	{
		await inner.DisposeAsync().ConfigureAwait(false);
		_disposed?.Invoke();
	}
}
