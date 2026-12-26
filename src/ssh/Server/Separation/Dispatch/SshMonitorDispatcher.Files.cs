// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// Files of an operating system account. An operation is taken only from a connection whose file subsystem the monitor
// allowed, and what carries it out enforces the policies itself. Specification: none (GoldBull design).
internal sealed partial class SshMonitorDispatcher
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed of when the connection ends.")]
	private ISshAccountServiceSession? _files;
	private bool _filesAllowed;

	private async ValueTask FilesAsync(SshMonitorSftp request, CancellationToken cancellationToken)
	{
		if (!_filesAllowed || Files() is not { } files)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

			return;
		}

		// Taken over, so that erasing the request when it was dispatched does not spoil the operation.
		byte[] operation = request.Operation;
		request.Operation = [];
		_ = await AnswerBesideAsync(
			request.Correlation,
			async () =>
			{
				try
				{
					ReadOnlyMemory<byte> result = await files.HandleAsync(operation, cancellationToken).ConfigureAwait(false);

					return ((SshMonitorMessage)new SshMonitorSftpResult { Result = result.ToArray() }, (Action?)null);
				}
				finally
				{
					CryptographicOperations.ZeroMemory(operation);
				}
			},
			cancellationToken).ConfigureAwait(false);
	}

	private ISshAccountServiceSession? Files()
	{
		if (_files is null && _host is { Settings.AccountFiles: { } service, UserPrograms: { } programs } host)
		{
			_files = service.OpenForMonitor(new SshAccountServiceContext(
				host.User, _connection, host.Settings.PathPolicies, host.Approvals, host.Audit, programs.FilesAsync));
		}

		return _files;
	}

	// The open files of the connection are closed, where the process of the account is still there to close them.
	private async Task EndFilesAsync()
	{
		if (_files is { } files)
		{
			await files.DisposeAsync().AsTask().WaitAsync(FarewellTime, CancellationToken.None)
				.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}
}
