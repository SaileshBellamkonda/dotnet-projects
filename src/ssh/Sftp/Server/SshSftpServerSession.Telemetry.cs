// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Sftp.Server;

// The reads and writes of a file, measured as one transfer. Specification: none (GoldBull design).
internal sealed partial class SshSftpServerSession
{
	private async ValueTask<SshSftpMessage> MeasureReadAsync(SshSftpReadMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerTransfer? transfer = TransferOf(message.Handle);
		transfer?.Reading();

		try
		{
			SshSftpMessage reply = await ReadAsync(message, cancellationToken).ConfigureAwait(false);

			if (reply is SshSftpDataMessage { Data.IsEmpty: false } data)
			{
				transfer?.Moved(SshSftpServerTelemetry.DOWNLOAD, data.Data.Length);
			}

			return reply;
		}
		catch (Exception failure)
		{
			transfer?.Failed(TypeOf(failure));

			throw;
		}
	}

	private async ValueTask<SshSftpMessage> MeasureWriteAsync(SshSftpWriteMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerTransfer? transfer = TransferOf(message.Handle);
		transfer?.Writing();

		try
		{
			SshSftpMessage reply = await WriteAsync(message, cancellationToken).ConfigureAwait(false);
			transfer?.Moved(SshSftpServerTelemetry.UPLOAD, message.Data.Length);

			return reply;
		}
		catch (Exception failure)
		{
			transfer?.Failed(TypeOf(failure));

			throw;
		}
	}

	// A handle that is not one of a file has no transfer; the request itself is refused further on.
	private SshSftpServerTransfer? TransferOf(ReadOnlyMemory<byte> handle) =>
		handle.Length == HANDLE_LENGTH
		&& _handles.TryGetValue(BinaryPrimitives.ReadUInt128BigEndian(handle.Span), out SshSftpServerHandle? held)
		&& held is SshSftpServerFileHandle file
			? file.Transfer ??= new SshSftpServerTransfer()
			: null;

	private static string TypeOf(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;
}
