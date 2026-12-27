// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A Windows helper process under the token of an account, in a job of its own.</summary>
/// <remarks>
/// <para>
/// The process is started with <c>CreateProcessAsUserW</c> and inherits its end of the channel and nothing else
/// (<see cref="SshWindowsProcessStart"/>). It gets the window station and desktop of its logon session, not those of the
/// server. It has ended (<see cref="Exited"/>) once its job holds no process: what it started ends with it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsHelperProcess : ISshHelperProcess
{
	// What a process whose channel closed has to end, and what ending a job takes at most.
	private static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan KillWait = TimeSpan.FromSeconds(30);

	private readonly SshWindowsNetworkProcess _process;
	private readonly TimeSpan _grace;
	private readonly Task _exited;
	private readonly Action<int>? _failed;

	private SshWindowsHelperProcess(SshWindowsNetworkProcess process, TimeSpan timeToClose, Action<int>? failed)
	{
		_process = process;
		_failed = failed;
		_grace = timeToClose > Grace ? timeToClose : Grace;
		_exited = EndedAsync();
	}

	public Stream Channel => _process.Channel;

	public Task Exited => _exited;

	public int ProcessId => _process.Id;

	/// <summary>Starts a helper.</summary>
	/// <param name="command">What the process runs.</param>
	/// <param name="role">The name of its role.</param>
	/// <param name="token">A primary token of the account.</param>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="startsPrograms">Whether the role starts programs of the account.</param>
	/// <param name="timeToClose">What the role takes to close what it opens.</param>
	/// <param name="failed">Gets the exit code of a process that ended on its own with a failure.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the process.</returns>
	/// <exception cref="IOException">Thrown when the system refuses a step, which the message names with its error.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The process object owns the job; a failed start disposes it.")]
	public static async Task<SshWindowsHelperProcess> StartAsync(
		SshNetworkCommand command,
		string role,
		SafeAccessTokenHandle token,
		string? serverName,
		bool startsPrograms,
		TimeSpan timeToClose,
		Action<int>? failed,
		CancellationToken cancellationToken = default)
	{
		// Both are held by SYSTEM and disabled until asked for.
		SshWindowsToken.EnablePrivileges("SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege");
		(Stream near, SafePipeHandle far) = await SshWindowsPipePair.CreateAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			using (far)
			{
				SafeFileHandle job = SshWindowsProcessStart.CreateJob(startsPrograms);

				try
				{
					(SafeProcessHandle process, int id) = SshWindowsProcessStart.Start(
						token,
						command.Path,
						SshNetworkArguments.Compose(command, SshNetworkArguments.HELPER + role, serverName, account: null),
						SshWindowsNetworkLauncher.EnvironmentOfChild,
						far,
						job,
						security: null,
						ownStation: true);

					return new SshWindowsHelperProcess(new SshWindowsNetworkProcess(process, id, job, near), timeToClose, failed);
				}
				catch
				{
					job.Dispose();

					throw;
				}
			}
		}
		catch
		{
			await near.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	public void Kill() => _process.Kill();

	/// <summary>Closes the channel, waits a bounded time for the process and everything it started, and kills what stays.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	/// <exception cref="IOException">Thrown when the job cannot be asked what it holds.</exception>
	/// <remarks>It returns also when something of the job does not end; <see cref="Exited"/> completes only when nothing does.</remarks>
	public async ValueTask DisposeAsync()
	{
		await _process.Channel.DisposeAsync().ConfigureAwait(false);

		try
		{
			await _exited.WaitAsync(_grace).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			_process.Kill();

			try
			{
				await _exited.WaitAsync(KillWait).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				// Whoever counts what runs waits for the end.
			}
		}
	}

	private async Task EndedAsync()
	{
		try
		{
			int code = await _process.Exited.ConfigureAwait(false);

			// 1 is what ending the job gives.
			if (code is not (0 or 1))
			{
				_failed?.Invoke(code);
			}

			await _process.EndJobAsync().ConfigureAwait(false);
		}
		finally
		{
			// The job ends what it still holds with its last handle. The channel stays for what is left to read.
			_process.Release();
		}
	}
}
