// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;

namespace GoldBull.Ssh.Server.Hosting;

// What outlives the serving of a connection: what a network process of its own reported when it ended, and the login of
// an account, which sessions that can be resumed keep.
// Specification: none (GoldBull design).
internal sealed partial class SshServerConnection
{
	// Where the network side runs in a process of its own: whether it lost the client, and whether it is gone.
	private bool _networkLost;
	private bool _networkEnded;

	// The sessions that run programs of the account under this connection's login and can outlive it, and whether the
	// connection has ended and left the login to them.
	private int _keeping;
	private bool _leftToSessions;

	/// <summary>Records that the network process lost the client without either side ending the connection.</summary>
	public void NetworkLost()
	{
		lock (_gate)
		{
			_networkLost = true;
		}
	}

	/// <summary>Records that the network process serves the connection no longer.</summary>
	/// <param name="keepLoss">Whether a loss it reported stands, which it does not where the monitor ended it.</param>
	public void NetworkEnded(bool keepLoss)
	{
		lock (_gate)
		{
			_networkEnded = true;
			_networkLost &= keepLoss;
		}
	}

	/// <summary>Keeps the login of the connection for a session that can outlive it, until the result is disposed.</summary>
	/// <returns>What gives the login up; after the connection has ended, the last one releases it.</returns>
	public IAsyncDisposable KeepAccount()
	{
		lock (_gate)
		{
			_keeping++;
		}

		return new Kept(this);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Teardown goes on whatever one part of it does.")]
	private async Task ReleaseAccountAsync()
	{
		// Last, as it closes the streams that are still open: what was relayed has drained by now.
		// Waited for, so that a server that stops leaves no session of an account open behind it.
		if (_userPrograms is { } programs)
		{
			// Its channel ends with the login, which is no loss of the process.
			await programs.DisposeAsync().ConfigureAwait(false);
		}

		if (_authority is ISshAuthorityRelease released)
		{
			try
			{
				await released.ReleaseAsync().ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				SshServerLog.Failed(_settings.Logger, SshServerTelemetry.ErrorType(exception), Id);
			}
		}
		else
		{
			_authority?.Dispose();
		}
	}

	private async ValueTask DropAccountAsync()
	{
		bool last;

		lock (_gate)
		{
			last = --_keeping == 0 && _leftToSessions;
			_leftToSessions &= !last;
		}

		if (last)
		{
			await ReleaseAccountAsync().ConfigureAwait(false);
		}
	}

	private sealed class Kept(SshServerConnection connection) : IAsyncDisposable
	{
		private SshServerConnection? _connection = connection;

		public ValueTask DisposeAsync() => Interlocked.Exchange(ref _connection, null)?.DropAccountAsync() ?? ValueTask.CompletedTask;
	}
}
