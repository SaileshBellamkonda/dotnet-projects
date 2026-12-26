// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Lets the program of a server also be the process that faces the network of one of its connections.</summary>
/// <remarks>
/// <para>
/// A separated server starts its own executable again for this. The first thing <c>Main</c> does is to hand its
/// arguments to <see cref="TryRunChildAsync"/> and to return when it answers <see langword="true"/>: such a process must
/// not read the server's configuration, its keys or its secrets.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public static class SshServerProcess
{
	// The exit codes of a network process that could not do its work.
	private const int NOT_STARTED_BY_SERVER = 2;
	private const int REFUSED = 3;

	// The monitor answers at once; a process it has forgotten does not stay.
	private static readonly TimeSpan HandshakeTime = TimeSpan.FromSeconds(30);

	/// <summary>Runs this program as a network process when a server started it as one.</summary>
	/// <param name="args">The arguments of <c>Main</c>.</param>
	/// <param name="network">
	/// Builds the services of the network process: the same server with the same algorithms, subsystems and channel
	/// handlers as the server that started it, and no host key, listener or secret. It is called only in such a process.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="false"/> when this is not a network process, and
	/// <see langword="true"/> when it was one and its work is done, with <see cref="Environment.ExitCode"/> set.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when the arguments are those of a network process but not complete.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown when a network process is asked for on a system other than Linux.</exception>
	/// <remarks>
	/// The process does not drop the identity of the server, so it separates the address spaces but not the privileges.
	/// </remarks>
	public static Task<bool> TryRunChildAsync(string[] args, Func<IServiceProvider> network, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(network);

		if (SshNetworkArguments.Parse(args) is not { } arguments)
		{
			return Task.FromResult(false);
		}

		return OperatingSystem.IsLinux()
			? RunAsync(arguments, network, cancellationToken)
			: throw new PlatformNotSupportedException("A separated server runs on Linux only.");
	}

	[SupportedOSPlatform("linux")]
	private static async Task<bool> RunAsync(SshNetworkArguments arguments, Func<IServiceProvider> network, CancellationToken cancellationToken)
	{
		// Asked first, then looked at: a parent that ended before the signal was asked for is seen by the second call.
		if (SshSeparationNative.ProcessControl(SshSeparationNative.PR_SET_PDEATHSIG, SshSeparationNative.SIGKILL, 0, 0, 0) != 0
			|| SshSeparationNative.ParentProcess() != arguments.Parent
			|| SshSeparationNative.Control(SshNetworkLauncher.CHANNEL, SshSeparationNative.F_SETFD, SshSeparationNative.FD_CLOEXEC) != 0)
		{
			Environment.ExitCode = NOT_STARTED_BY_SERVER;

			return true;
		}

		using SafeSocketHandle handle = new(SshNetworkLauncher.CHANNEL, ownsHandle: true);
		using Socket socket = new(handle);
		NetworkStream channel = new(socket, ownsSocket: false);
		await using (channel.ConfigureAwait(false))
		{
			IServiceProvider provider = network();

			try
			{
				using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				bound.CancelAfter(HandshakeTime);
				// Asked before anything of the server is made: a process that faces the client holds no host key.
				if (provider.GetRequiredService<SshServerSetup>().HasAny(SshServerHandlerFeatureSeams.HOST_KEY))
				{
					Environment.ExitCode = REFUSED;

					return true;
				}

				IReadOnlyList<string> manifest = SshServerManifest.Of(provider, arguments.ServerName);

				if (await SshServerHandshake.OfferAsync(channel, manifest, bound.Token).ConfigureAwait(false) is null)
				{
					Environment.ExitCode = REFUSED;
				}
				else if (arguments.Mode == SshNetworkArguments.SERVE)
				{
					await SshNetworkServe.RunAsync(channel, provider, arguments.ServerName, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is IOException or SshException)
			{
				Environment.ExitCode = REFUSED;
			}
			finally
			{
				await DisposeAsync(provider).ConfigureAwait(false);
			}
		}

		return true;
	}

	private static async ValueTask DisposeAsync(IServiceProvider provider)
	{
		if (provider is IAsyncDisposable asynchronous)
		{
			await asynchronous.DisposeAsync().ConfigureAwait(false);
		}
		else
		{
			(provider as IDisposable)?.Dispose();
		}
	}
}
