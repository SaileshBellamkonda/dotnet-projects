// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

// Asks the middleware of the connection before an operation: nothing of a refused one is sent.
// Specification: none (GoldBull design).
internal sealed partial class SshSftpClient
{
	private const string REFUSED = "A middleware of the client refused the operation.";

	/// <summary>Runs an operation behind the middleware.</summary>
	/// <param name="operation">What is done.</param>
	/// <param name="path">The path it is done to, or <see langword="null"/>.</param>
	/// <param name="send">Carries it out.</param>
	/// <param name="target">The second path, or <see langword="null"/>.</param>
	/// <param name="extension">The extension of the application, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	internal ValueTask<T> AskAsync<T>(
		SshSftpClientOperation operation,
		string? path,
		Func<CancellationToken, ValueTask<T>> send,
		string? target = null,
		string? extension = null,
		CancellationToken cancellationToken = default)
	{
		if (_middleware is not { } middleware)
		{
			return send(cancellationToken);
		}

		return middleware.PassAsync(
			() => new SshSftpClientMiddlewareContext
			{
				ClientName = middleware.ClientName,
				Identity = middleware.Identity,
				Items = middleware.Items,
				Operation = operation,
				Path = path,
				TargetPath = target,
				ExtensionName = extension,
			},
			send,
			() => new SshAuditEvent
			{
				Type = SshAuditEventTypes.FILE_OPERATION,
				Time = default,
				Outcome = SshAuditOutcome.Denied,
				Action = operation.ToString(),
				Target = path ?? extension,
			},
			static name => new SshSftpException(REFUSED, new SshClientMiddlewareRefusedException(REFUSED) { Middleware = name })
			{
				Status = SshSftpStatusCode.PermissionDenied,
			},
			cancellationToken);
	}

	private async ValueTask TellAsync(
		SshSftpClientOperation operation,
		string? path,
		Func<CancellationToken, ValueTask> send,
		string? target = null,
		CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			operation,
			path,
			async token =>
			{
				await send(token).ConfigureAwait(false);

				return true;
			},
			target,
			cancellationToken: cancellationToken).ConfigureAwait(false);

	/// <summary>Moves a file behind the middleware, which are asked once for the whole of it.</summary>
	/// <remarks>A refusal fails as every other failure of a transfer does.</remarks>
	internal async ValueTask<T> TransferAsync<T>(
		SshSftpClientOperation operation,
		string path,
		Func<CancellationToken, ValueTask<T>> move,
		CancellationToken cancellationToken = default)
	{
		try
		{
			return await AskAsync(operation, path, move, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException refused) when (refused.InnerException is SshClientMiddlewareRefusedException)
		{
			string moved = operation == SshSftpClientOperation.OpenForReading ? "downloaded" : "uploaded";

			throw new SshSftpTransferException($"The file could not be {moved}.", refused) { RemotePath = path };
		}
	}

	/// <summary>Puts a file in the place of one that a rename cannot replace.</summary>
	/// <remarks>
	/// The caller asked about the rename already. The removal is asked about before anything is sent, since once the old
	/// file is gone the rename has to follow: both are sent whether or not the caller still waits.
	/// </remarks>
	internal async Task ReplaceByRemovingAsync(string partial, string target, CancellationToken cancellationToken = default) =>
		await TellAsync(
			SshSftpClientOperation.Remove,
			target,
			async token =>
			{
				token.ThrowIfCancellationRequested();
				await RemoveAndRenameAsync(partial, target, CancellationToken.None).WaitAsync(token).ConfigureAwait(false);
			},
			cancellationToken: cancellationToken).ConfigureAwait(false);

	private async Task RemoveAndRenameAsync(string partial, string target, CancellationToken cancellationToken = default)
	{
		await ConfirmedAsync(PathRequest(SshSftpPacketTypes.REMOVE, target), cancellationToken).ConfigureAwait(false);
		await ConfirmedAsync(new SshSftpRenameMessage(0, partial, target, SshSftpRenameOptions.None), cancellationToken).ConfigureAwait(false);
	}
}
