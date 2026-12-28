// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Starts a network process once without a client, to see that it fits the monitor.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshNetworkCheck
{
	/// <summary>Starts a network process, takes its hello and lets it end.</summary>
	/// <param name="command">The program.</param>
	/// <param name="provider">The services of the monitor.</param>
	/// <param name="name">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="account">The account the process takes, or <see langword="null"/> for none.</param>
	/// <param name="timeout">How long the process has to say hello.</param>
	/// <param name="accounts">Whether the server has operating system accounts, which the process then holds itself to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the process does not start, does not answer in time or differs.</exception>
	[SupportedOSPlatform("linux")]
	public static Task RunAsync(
		SshNetworkCommand command,
		IServiceProvider provider,
		string? name,
		SshLinuxAccount? account,
		TimeSpan timeout,
		bool accounts = false,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return CheckAsync(
			() => SshNetworkLauncher.StartAsync(command.Path, SshNetworkArguments.Compose(
				command, accounts ? SshNetworkArguments.CHECK_ACCOUNTS : SshNetworkArguments.CHECK, name, account)),
			provider,
			name,
			account is not null,
			timeout,
			cancellationToken);
	}

	/// <summary>Starts a Windows network process once and compares what it registers with what the server registers.</summary>
	/// <param name="command">What a network process runs.</param>
	/// <param name="provider">The services of the server.</param>
	/// <param name="name">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="restricted">Whether the process runs under the restricted token.</param>
	/// <param name="timeout">The longest time the process has to say hello.</param>
	/// <param name="accounts">Whether the server has operating system accounts.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the process cannot be started or does not fit the server.</exception>
	[SupportedOSPlatform("windows")]
	public static Task RunWindowsAsync(
		SshNetworkCommand command,
		IServiceProvider provider,
		string? name,
		bool restricted,
		TimeSpan timeout,
		bool accounts = false,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return CheckAsync(
			() => SshWindowsNetworkLauncher.StartAsync(
				command.Path,
				SshNetworkArguments.Compose(
					command, accounts ? SshNetworkArguments.CHECK_ACCOUNTS : SshNetworkArguments.CHECK, name, account: null, restricted),
				restricted,
				cancellationToken: cancellationToken),
			provider,
			name,
			restricted,
			timeout,
			cancellationToken);
	}

	private static async Task CheckAsync(
		Func<Task<SshNetworkProcess>> start,
		IServiceProvider provider,
		string? name,
		bool takesIdentity,
		TimeSpan timeout,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<string> manifest = SshServerManifest.Of(provider, name);
		SshNetworkProcess process;

		try
		{
			process = await start().ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw new InvalidOperationException("The network process could not be started.", exception);
		}

		await using (process.ConfigureAwait(false))
		{
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			bound.CancelAfter(timeout);
			SshMonitorGate gate = new(new SshMonitorStateMachine(TimeProvider.System), audit: null, guard: null, remoteEndPoint: null, process.Kill);

			try
			{
				await SshServerHandshake
					.AcceptAsync(gate, process.Channel, manifest, Encoding.ASCII.GetBytes("SSH-2.0-check"), bound.Token)
					.ConfigureAwait(false);
			}
			catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
			{
				process.Kill();

				throw new InvalidOperationException("The network process did not say hello in time.", exception);
			}
			catch (InvalidOperationException exception)
			{
				// The process ends before it says anything when it cannot take the account.
				if (takesIdentity && await process.RefusedIdentityAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false))
				{
					process.Kill();

					string message = new SshNetworkIdentityException().Message;

					// A Windows process says what it found wrong with its token.
					throw new InvalidOperationException(OperatingSystem.IsWindows() ? message + " " + exception.Message : message, exception);
				}

				// One that says hello and differs waits for the answer, so only one that left is waited for.
				string ending = await process.EndingAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
				process.Kill();

				throw new InvalidOperationException(exception.Message + ending, exception);
			}
		}
	}
}
