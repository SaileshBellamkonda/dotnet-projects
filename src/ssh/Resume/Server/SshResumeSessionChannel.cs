// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>The channel a program sees: the same one over every connection.</summary>
/// <remarks>Specification: RFC 4254 sections 5.2 and 6.10.</remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The streams hold nothing to release.")]
internal sealed class SshResumeSessionChannel(SshResumeServerSession session, SshResumeStream replay) : ISshChannel
{
	private readonly SshResumeProgramStream _stream = new(replay);

	// What the program closes is its writing side only, so that closing a stream ends no session.
	private readonly SshResumeProgramStream _errors = new(replay, readable: false);

	public ISshConnection Connection => session.Connection;

	public string ChannelType => SshChannelTypes.SESSION;

	public ReadOnlyMemory<byte> PeerData => ReadOnlyMemory<byte>.Empty;

	public Task Closed => session.Over;

	public Stream Stream => _stream;

	// No extended data is sent: one count then names a position in what was sent.
	public Stream GetExtendedDataStream(uint dataType) => dataType == SshExtendedDataTypes.STANDARD_ERROR ? _errors : Stream.Null;

	public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		session.SendAsync(request, cancellationToken);

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		replay.CompleteWrites();

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		session.Close();

		return ValueTask.CompletedTask;
	}
}
