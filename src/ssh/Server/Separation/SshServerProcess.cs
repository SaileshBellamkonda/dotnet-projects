// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.UserProcess;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Lets the program of a server also be the process that faces the network of one of its connections.</summary>
/// <remarks>
/// <para>
/// A separated server starts its own executable again for this. The first thing <c>Main</c> does is to hand its
/// arguments to <see cref="TryRunChildAsync"/> and to return when it answers <see langword="true"/>: such a process must
/// not read the server's configuration, its keys or its secrets.
/// </para>
/// <para>
/// Call it on the main thread, before anything is awaited: the signal that ends the process with its server belongs to
/// the thread that asks for it (prctl(2)).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public static class SshServerProcess
{
	// The exit codes of a network process that could not do its work.
	private const int NOT_STARTED_BY_SERVER = 2;
	private const int REFUSED = 3;

	// signal(7).
	private const int SIGTERM = 15;

	/// <summary>The exit code of a network process that could not take or prove the identity it was given.</summary>
	internal const int IDENTITY_REFUSED = 4;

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
	/// <exception cref="PlatformNotSupportedException">Thrown when a network process is asked for on a system other than Linux and Windows.</exception>
	/// <remarks>
	/// Before it reads anything, the process takes the identity of the service account of the server and proves that in
	/// each of its threads; when it cannot, it ends. On Windows the server starts it under a restricted token, which it
	/// checks before it takes its client. A helper process (<c>ISshHelperProcessRole</c>) likewise takes the
	/// identity the server names for it before <paramref name="network"/> is called. Where the server names none, as for
	/// an account with user id 0, <paramref name="network"/> and the role run with the identity of the server.
	/// </remarks>
	public static Task<bool> TryRunChildAsync(string[] args, Func<IServiceProvider> network, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(network);

		if (SshNetworkArguments.Parse(args) is not { } arguments)
		{
			return Task.FromResult(false);
		}

		if (OperatingSystem.IsWindows())
		{
			return RunWindowsAsync(arguments, network, cancellationToken);
		}

		return OperatingSystem.IsLinux()
			? RunAsync(arguments, network, cancellationToken)
			: throw new PlatformNotSupportedException("A separated server runs on Linux and Windows.");
	}

	// Everything up to the first await runs on the caller's thread, the main one, which the signal belongs to (prctl(2)).
	[SupportedOSPlatform("linux")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The serving takes the socket over and disposes of it itself.")]
	private static Task<bool> RunAsync(SshNetworkArguments arguments, Func<IServiceProvider> network, CancellationToken cancellationToken)
	{
		// Before the descriptors are touched. A change of identity clears the signal asked for below.
		if (arguments.Account is { } account && !SshLinuxIdentity.TryTake(account))
		{
			Environment.ExitCode = IDENTITY_REFUSED;

			return Task.FromResult(true);
		}

		// Handed to the serving below, which disposes of it; nothing is read from it before the checks.
		Socket? owned = Channel();

		TimeSpan timeToClose = TimeSpan.Zero;

		// Before anything of the application is made. The change clears the signal asked for below.
		if (owned is not null && arguments.Mode.StartsWith(SshNetworkArguments.HELPER, StringComparison.Ordinal))
		{
			int refusal = TakeHelperIdentity(owned, out timeToClose);

			if (refusal != 0)
			{
				owned.Dispose();
				Environment.ExitCode = refusal;

				return Task.FromResult(true);
			}
		}

		// A process with something to close is not killed with its server: it is asked to end, and the channel it reads ends
		// with the server. Taken before the signal can arrive.
		PosixSignalRegistration? outlive = timeToClose > TimeSpan.Zero ? OutliveServer(arguments.Parent, timeToClose) : null;
		nuint signal = outlive is null ? (nuint)SshSeparationNative.SIGKILL : SIGTERM;

		// Asked first, then looked at: a parent that ended before the signal was asked for is seen by the second call.
		if (SshSeparationNative.ProcessControl(SshSeparationNative.PR_SET_PDEATHSIG, signal, 0, 0, 0) != 0
			|| SshSeparationNative.ParentProcess() != arguments.Parent
			|| owned is null)
		{
			outlive?.Dispose();
			owned?.Dispose();
			Environment.ExitCode = NOT_STARTED_BY_SERVER;

			return Task.FromResult(true);
		}

		return ServeSocketAsync(owned, outlive, arguments, network, cancellationToken);
	}

	[SupportedOSPlatform("linux")]
	private static async Task<bool> ServeSocketAsync(
		Socket socket,
		PosixSignalRegistration? outlive,
		SshNetworkArguments arguments,
		Func<IServiceProvider> network,
		CancellationToken cancellationToken)
	{
		using Socket owned = socket;
		using PosixSignalRegistration? signalled = outlive;
		NetworkStream channel = new(owned, ownsSocket: false);
		await using (channel.ConfigureAwait(false))
		{
			await ServeAsync(channel, arguments, network, LinuxClient, cancellationToken).ConfigureAwait(false);
		}

		return true;

		[SupportedOSPlatform("linux")]
		static ISshCarrier LinuxClient(EndPoint? remote, EndPoint? local) =>
			new SshNetworkCarrier(SshInheritedSocket.Open(SshNetworkLauncher.CLIENT), remote, local);
	}

	// The job of the server ends the process with it, so there is no parent to watch.
	[SupportedOSPlatform("windows")]
	private static async Task<bool> RunWindowsAsync(SshNetworkArguments arguments, Func<IServiceProvider> network, CancellationToken cancellationToken)
	{
		if (Environment.GetEnvironmentVariable(SshWindowsNetworkLauncher.CHANNEL_VARIABLE) is not { } value
			|| !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long handle))
		{
			Environment.ExitCode = NOT_STARTED_BY_SERVER;

			return true;
		}

		// Before anything of the client is taken.
		if (arguments.Restricted && SshWindowsToken.CurrentRefusal() is { } refusal)
		{
			await ReportRefusalAsync((nint)handle, refusal, cancellationToken).ConfigureAwait(false);
			Environment.ExitCode = IDENTITY_REFUSED;

			return true;
		}

		try
		{
			// A program the process starts, which may be any a handler of an account starts, is not to get the channel.
			if (!SshWindowsSeparationNative.SetHandleInformation((nint)handle, mask: 1, flags: 0))
			{
				Environment.ExitCode = REFUSED;

				return true;
			}

			Stream channel = SshWindowsHandover.OpenPipeStream((nint)handle);
			await using (channel.ConfigureAwait(false))
			{
				// A helper is under the token of its account and serves no client.
				if (arguments.Mode.StartsWith(SshNetworkArguments.HELPER, StringComparison.Ordinal))
				{
					await ServeAsync(
						channel,
						arguments,
						network,
						static (_, _) => throw new InvalidOperationException("A helper has no client."),
						cancellationToken).ConfigureAwait(false);

					return true;
				}

				Socket? socket;
				Stream? pipe;

				using (CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
				{
					bound.CancelAfter(HandshakeTime);
					(socket, pipe) = await SshWindowsHandover.ReadAsync(channel, bound.Token).ConfigureAwait(false);
				}

				using Socket? owned = socket;
				await using ConfiguredAsyncDisposable held = (pipe ?? Stream.Null).ConfigureAwait(false);
				await ServeAsync(channel, arguments, network, WindowsClient, cancellationToken).ConfigureAwait(false);

				ISshCarrier WindowsClient(EndPoint? remote, EndPoint? local) =>
					pipe is not null
						? new SshNetworkPipeCarrier(pipe, remote, local)
						: new SshNetworkCarrier(socket ?? throw new IOException("The server handed over no client."), remote, local);
			}
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException)
		{
			Environment.ExitCode = REFUSED;
		}

		return true;
	}

	// The server writes the client before it listens: that is read and left unopened, and the reason takes the hello's place.
	[SupportedOSPlatform("windows")]
	private static async Task ReportRefusalAsync(nint handle, string refusal, CancellationToken cancellationToken)
	{
		try
		{
			Stream channel = SshWindowsHandover.OpenPipeStream(handle);
			await using (channel.ConfigureAwait(false))
			{
				using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				bound.CancelAfter(HandshakeTime);
				_ = await channel.ReadAsync(new byte[8192], bound.Token).ConfigureAwait(false);
				await SshServerHandshake.RefuseAsync(channel, refusal, bound.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException)
		{
			// The exit code still says that the identity was refused.
		}
	}

	private static async Task ServeAsync(
		Stream channel,
		SshNetworkArguments arguments,
		Func<IServiceProvider> network,
		Func<EndPoint?, EndPoint?, ISshCarrier> client,
		CancellationToken cancellationToken)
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

				return;
			}

			if (arguments.Mode.StartsWith(SshNetworkArguments.HELPER, StringComparison.Ordinal))
			{
				await RunHelperAsync(provider, arguments.Mode[SshNetworkArguments.HELPER.Length..], channel, cancellationToken).ConfigureAwait(false);

				return;
			}

			// The registrations of this process are its own: the monitor's check does not see them.
			if (arguments.Mode is SshNetworkArguments.CHECK_ACCOUNTS or SshNetworkArguments.SERVE_ACCOUNTS)
			{
				SshAccountWork.Require(provider, arguments.ServerName);
			}

			IReadOnlyList<string> manifest = SshServerManifest.Of(provider, arguments.ServerName);

			if (await SshServerHandshake.OfferAsync(channel, manifest, bound.Token).ConfigureAwait(false) is null)
			{
				Environment.ExitCode = REFUSED;
			}
			else if (arguments.Mode is SshNetworkArguments.SERVE or SshNetworkArguments.SERVE_ACCOUNTS)
			{
				await SshNetworkServe.RunAsync(
					channel, provider, arguments.ServerName, arguments.Mode == SshNetworkArguments.SERVE_ACCOUNTS, client, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or SshException or InvalidOperationException)
		{
			Environment.ExitCode = REFUSED;
		}
		finally
		{
			await DisposeAsync(provider).ConfigureAwait(false);
		}
	}

	// Gives 0 when the process has the identity it was told to take, and otherwise the code to exit with.
	[SupportedOSPlatform("linux")]
	private static int TakeHelperIdentity(Socket socket, out TimeSpan timeToClose)
	{
		timeToClose = TimeSpan.Zero;

		try
		{
			// The server writes the identity at once; a process it has forgotten does not stay.
			socket.ReceiveTimeout = (int)HandshakeTime.TotalMilliseconds;
			using NetworkStream channel = new(socket, ownsSocket: false);
			(SshHelperIdentity? identity, timeToClose) = SshHelperPreamble.Read(channel);
			socket.ReceiveTimeout = 0;

			return identity is null || SshLinuxUserIdentity.TryTake(identity.User, identity.Groups) ? 0 : IDENTITY_REFUSED;
		}
		catch (Exception exception) when (exception is IOException or SocketException)
		{
			return REFUSED;
		}
	}

	// SIGTERM is left without effect while the server lives, since a whole control group may get it when a service stops
	// and the server still needs the helper then. Once the server is gone, the process has the given time to end.
	[SupportedOSPlatform("linux")]
	private static PosixSignalRegistration OutliveServer(int server, TimeSpan timeToClose) =>
		PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
		{
			context.Cancel = true;

			if (SshSeparationNative.ParentProcess() == server)
			{
				return;
			}

			new Thread(() =>
			{
				Thread.Sleep(timeToClose);
				_ = SshSeparationNative.Kill(Environment.ProcessId, SshSeparationNative.SIGKILL);
			})
			{ IsBackground = true }.Start();
		});

	// A helper is told nothing before its role reads the channel: it has no names to agree on.
	private static async Task RunHelperAsync(IServiceProvider provider, string name, Stream channel, CancellationToken cancellationToken)
	{
		ISshHelperProcessRole? role = provider.GetServices<ISshHelperProcessRole>().FirstOrDefault(candidate => candidate.Name == name);

		if (role is null)
		{
			Environment.ExitCode = REFUSED;

			return;
		}

		await role.RunAsync(channel, cancellationToken).ConfigureAwait(false);
	}

	[SupportedOSPlatform("linux")]
	private static Socket? Channel()
	{
		try
		{
			return SshInheritedSocket.Open(SshNetworkLauncher.CHANNEL);
		}
		catch (IOException)
		{
			return null;
		}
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
