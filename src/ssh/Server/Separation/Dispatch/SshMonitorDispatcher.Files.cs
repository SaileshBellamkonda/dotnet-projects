// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// What a subsystem does for an operating system account. A request is taken only from a connection whose subsystem the
// monitor allowed, and what carries it out enforces the rules itself. Specification: none (GoldBull design).
internal sealed partial class SshMonitorDispatcher
{
	private readonly HashSet<string> _servicesAllowed = new(StringComparer.Ordinal);

	// One for a subsystem, made at its first request and disposed of when the connection ends.
	private readonly Dictionary<string, ISshAccountServiceSession> _services = new(StringComparer.Ordinal);

	private ValueTask FilesAsync(SshMonitorSftp request, CancellationToken cancellationToken)
	{
		// Taken over, so that erasing the request when it was dispatched does not spoil the operation.
		byte[] operation = request.Operation;
		request.Operation = [];

		return ServeAsync(
			request.Correlation,
			Service(static service => service.UsesAccountProcess),
			operation,
			static result => new SshMonitorSftpResult { Result = result },
			cancellationToken);
	}

	private ValueTask ServiceAsync(SshMonitorService request, CancellationToken cancellationToken)
	{
		byte[] operation = request.Operation;
		request.Operation = [];

		return ServeAsync(
			request.Correlation,
			Service(service => !service.UsesAccountProcess && service.SubsystemName == request.Subsystem),
			operation,
			static result => new SshMonitorServiceResult { Result = result },
			cancellationToken);
	}

	private async ValueTask ServeAsync(
		uint correlation,
		ISshAccountServiceSession? session,
		byte[] operation,
		Func<byte[], SshMonitorMessage> answer,
		CancellationToken cancellationToken)
	{
		if (session is null)
		{
			CryptographicOperations.ZeroMemory(operation);
			await RefuseAsync(correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

			return;
		}

		_ = await AnswerBesideAsync(
			correlation,
			async () =>
			{
				try
				{
					ReadOnlyMemory<byte> result = await session.HandleAsync(operation, cancellationToken).ConfigureAwait(false);

					return (answer(result.ToArray()), (Action?)null);
				}
				finally
				{
					CryptographicOperations.ZeroMemory(operation);
				}
			},
			cancellationToken).ConfigureAwait(false);
	}

	private ISshAccountServiceSession? Service(Func<ISshAccountService, bool> wanted)
	{
		if (_host is not { } host
			|| host.Settings.AccountServices.FirstOrDefault(service => wanted(service) && _servicesAllowed.Contains(service.SubsystemName)) is not { } found)
		{
			return null;
		}

		if (_services.TryGetValue(found.SubsystemName, out ISshAccountServiceSession? session))
		{
			return session;
		}

		// Only a service that works there needs the process of the account.
		if (found.UsesAccountProcess && host.UserPrograms is null)
		{
			return null;
		}

		SshUserPrograms? programs = host.UserPrograms;
		session = found.OpenForMonitor(new SshAccountServiceContext(
			host.User,
			_connection,
			host.Settings.PathPolicies,
			host.Approvals,
			host.Audit,
			programs is null
				? static (_, _) => throw new InvalidOperationException("There is no process of the account.")
				: programs.FilesAsync));
		_services.Add(found.SubsystemName, session);

		return session;
	}

	// The open files of the connection are closed, where the process of the account is still there to close them.
	private async Task EndServicesAsync()
	{
		foreach (ISshAccountServiceSession session in _services.Values)
		{
			await session.DisposeAsync().AsTask().WaitAsync(FarewellTime, CancellationToken.None)
				.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}
}
