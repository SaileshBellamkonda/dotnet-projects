// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Middleware;
using GoldBull.Ssh.Sftp.Client.Middleware;
using GoldBull.Ssh.Sftp.Server.Middleware;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.AotSmoke;

/// <summary>Logging in, running a command and exchanging keys again.</summary>
internal static class SessionSteps
{
	public static async Task RunAsync(SmokeClient client, CancellationToken cancellationToken)
	{
		SmokeOutput.Section("session");
		await using ISshConnection connection = await client.ConnectAsync(cancellationToken);
		SmokeOutput.Check("a command copies its input", await SmokeClient.EchoesAsync(connection, 256 * 1024, cancellationToken));
		await connection.RequestKeyExchangeAsync(cancellationToken);
		SmokeOutput.Check("and does so after a key re-exchange", await SmokeClient.EchoesAsync(connection, 1024, cancellationToken));
	}
}

/// <summary>Files over SFTP, against a local folder.</summary>
internal static class SftpSteps
{
	public static async Task RunAsync(SmokeClient client, CancellationToken cancellationToken)
	{
		SmokeOutput.Section("sftp");
		await using ISshConnection connection = await client.ConnectAsync(cancellationToken);
		await using ISshSftpClient sftp = await client.Sftp.OpenAsync(connection, cancellationToken);
		byte[] data = RandomNumberGenerator.GetBytes(300 * 1024);

		await sftp.CreateDirectoryAsync("/folder", new SshSftpAttributes(), cancellationToken);
		long sent = await sftp.UploadAsync(new MemoryStream(data), "/folder/file", cancellationToken: cancellationToken);
		SmokeOutput.Check("a file is uploaded", sent == data.Length);

		using MemoryStream back = new();
		await sftp.DownloadAsync("/folder/file", back, cancellationToken: cancellationToken);
		SmokeOutput.Check("and downloaded unchanged", back.ToArray().AsSpan().SequenceEqual(data));

		await sftp.RenameAsync("/folder/file", "/folder/renamed", cancellationToken: cancellationToken);
		List<string> names = [];

		await foreach (SshSftpEntry entry in sftp.ReadDirectoryAsync("/folder", cancellationToken))
		{
			names.Add(entry.Name);
		}

		SmokeOutput.Check("the folder lists it under its new name", names.Contains("renamed") && !names.Contains("file"));
		await sftp.RemoveFileAsync("/folder/renamed", cancellationToken);
		await sftp.RemoveDirectoryAsync("/folder", cancellationToken);
		SmokeOutput.Check("both are removed", await sftp.GetRealPathAsync("/", cancellationToken) == "/");
	}
}

/// <summary>The four tunnels, each carrying bytes to a server of this process that sends them back.</summary>
internal static class TunnelSteps
{
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The finally block awaits the serving before the listener is disposed.")]
	public static async Task RunAsync(SmokeClient client, CancellationToken cancellationToken)
	{
		SmokeOutput.Section("tunnels");
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using TcpListener echo = new(IPAddress.Loopback, 0);
		echo.Start();
		int port = ((IPEndPoint)echo.LocalEndpoint).Port;
		Task serving = EchoAsync(echo, stop.Token);

		try
		{
			await TunnelAsync(client, port, cancellationToken);
		}
		finally
		{
			await stop.CancelAsync();
			await serving;
		}
	}

	private static async Task TunnelAsync(SmokeClient client, int port, CancellationToken cancellationToken)
	{
		string loopback = IPAddress.Loopback.ToString();
		SshForwardingEndpoint target = new(loopback, port);

		await using ISshConnection connection = await client.ConnectAsync(cancellationToken);

		await using (SshTcpForwarding local = await connection.ForwardLocalTcpAsync(target, new SshForwardingEndpoint(loopback, 0), cancellationToken: cancellationToken))
		{
			SmokeOutput.Check("local forwarding", await ReachesAsync(local.Binding.Port, [], 0, cancellationToken));
		}

		await using (SshTcpForwarding remote = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint(loopback, 0), target, cancellationToken: cancellationToken))
		{
			SmokeOutput.Check("remote forwarding", await ReachesAsync(remote.Binding.Port, [], 0, cancellationToken));
		}

		await using (SshSocks5Forwarding socks = await connection.ForwardDynamicSocks5Async(cancellationToken: cancellationToken))
		{
			// The greeting without authentication and a CONNECT to the loopback address (RFC 1928 sections 3 and 4); the answers are 2 and 10 bytes.
			byte[] request = [5, 1, 0, 5, 1, 0, 1, 127, 0, 0, 1, (byte)(port >> 8), (byte)port];
			SmokeOutput.Check("dynamic SOCKS5 forwarding", await ReachesAsync(socks.Binding.Port, request, 12, cancellationToken));
		}

		await using (SshHttpConnectForwarding http = await connection.ForwardHttpConnectAsync(cancellationToken: cancellationToken))
		{
			byte[] request = Encoding.ASCII.GetBytes($"CONNECT {loopback}:{port} HTTP/1.1\r\nHost: {loopback}:{port}\r\n\r\n");
			SmokeOutput.Check("HTTP CONNECT forwarding", await ReachesAsync(http.Binding.Port, request, -1, cancellationToken));
		}
	}

	// Connects, says the request of the proxy protocol, reads its answer and then expects its own bytes back. An answer length of -1 stands for a header that ends with an empty line.
	private static async Task<bool> ReachesAsync(int port, byte[] request, int answer, CancellationToken cancellationToken)
	{
		using TcpClient tcp = new();
		await tcp.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
		NetworkStream stream = tcp.GetStream();
		await stream.WriteAsync(request, cancellationToken);

		if (answer >= 0)
		{
			await stream.ReadExactlyAsync(new byte[answer], cancellationToken);
		}
		else
		{
			List<byte> header = [];
			byte[] one = new byte[1];

			while (header.Count < 4 || header is not [.., 13, 10, 13, 10])
			{
				await stream.ReadExactlyAsync(one, cancellationToken);
				header.Add(one[0]);
			}
		}

		byte[] data = RandomNumberGenerator.GetBytes(4096);
		await stream.WriteAsync(data, cancellationToken);
		byte[] back = new byte[data.Length];
		await stream.ReadExactlyAsync(back, cancellationToken);

		return back.AsSpan().SequenceEqual(data);
	}

	private static async Task EchoAsync(TcpListener listener, CancellationToken cancellationToken)
	{
		List<Task> open = [];

		try
		{
			while (true)
			{
				open.Add(CopyAsync(await listener.AcceptTcpClientAsync(cancellationToken), cancellationToken));
			}
		}
		catch (OperationCanceledException)
		{
			// The end of the step.
		}

		await Task.WhenAll(open);

		static async Task CopyAsync(TcpClient client, CancellationToken cancellationToken)
		{
			using (client)
			{
				try
				{
					NetworkStream stream = client.GetStream();
					await stream.CopyToAsync(stream, cancellationToken);
				}
				catch (Exception exception) when (exception is IOException or OperationCanceledException)
				{
					// The tunnel ended first.
				}
			}
		}
	}
}

/// <summary>A connection for each registered algorithm that every supported platform has.</summary>
internal static class AlgorithmSteps
{
	// Names that depend on the platform's cryptography are left out of the fixed lines; the registrations themselves are checked for every package.
	private static readonly (SshAlgorithmCategory Category, string Name)[] Algorithms =
	[
		(SshAlgorithmCategory.KeyExchange, "ecdh-sha2-nistp256"),
		(SshAlgorithmCategory.KeyExchange, "ecdh-sha2-nistp384"),
		(SshAlgorithmCategory.KeyExchange, "ecdh-sha2-nistp521"),
		(SshAlgorithmCategory.Cipher, "aes128-gcm@openssh.com"),
		(SshAlgorithmCategory.Cipher, "aes256-gcm@openssh.com"),
		(SshAlgorithmCategory.Cipher, "aes128-ctr"),
		(SshAlgorithmCategory.Cipher, "aes256-ctr"),
		(SshAlgorithmCategory.Cipher, "aes256-cbc"),
		(SshAlgorithmCategory.HostKey, "ecdsa-sha2-nistp256"),
		(SshAlgorithmCategory.HostKey, "ecdsa-sha2-nistp521"),
		(SshAlgorithmCategory.HostKey, "rsa-sha2-256"),
		(SshAlgorithmCategory.HostKey, "rsa-sha2-512"),
		(SshAlgorithmCategory.HostKey, "ecdsa-sha2-nistp256-cert"),
		(SshAlgorithmCategory.HostKey, "x509v3-ecdsa-sha2-nistp256"),
		(SshAlgorithmCategory.Compression, "zlib@openssh.com"),
	];

	public static async Task RunAsync(SmokeServer server, CancellationToken cancellationToken)
	{
		SmokeOutput.Section("algorithms");

		await using (SmokeClient all = new(server))
		{
			SmokeOutput.Check("legacy algorithms are registered", all.Registry.Ciphers.TryGet("aes256-cbc", out _));
			SmokeOutput.Check("certificate algorithms are registered", all.Registry.PublicKeyAlgorithms.TryGet("ecdsa-sha2-nistp256-cert", out _));
			SmokeOutput.Check("X.509 algorithms are registered", all.Registry.PublicKeyAlgorithms.TryGet("x509v3-ecdsa-sha2-nistp256", out _));
		}

		foreach ((SshAlgorithmCategory category, string name) in Algorithms)
		{
			SmokeOutput.Check(name, await ConnectsWithAsync(server, category, name, cancellationToken));
		}

		// Which of these exist depends on the platform's cryptography, so they share one line.
		bool postQuantum = true;
		string[] names;

		await using (SmokeClient all = new(server))
		{
			names = [.. all.Registry.KeyExchanges.Names.Where(static name => name.StartsWith("mlkem", StringComparison.Ordinal))];
		}

		foreach (string name in names)
		{
			if (!await ConnectsWithAsync(server, SshAlgorithmCategory.KeyExchange, name, cancellationToken))
			{
				await Console.Error.WriteLineAsync($"No connection with {name}.");
				postQuantum = false;
			}
		}

		SmokeOutput.Check("every ML-KEM key exchange this platform has", postQuantum);
	}

	private static async Task<bool> ConnectsWithAsync(SmokeServer server, SshAlgorithmCategory category, string name, CancellationToken cancellationToken)
	{
		await using SmokeClient client = new(server, algorithms => algorithms.UpdateAlgorithmOrder(SmokeServer.OWNER, category, _ => [name]));
		await using ISshConnection connection = await client.ConnectAsync(cancellationToken);
		string used = category switch
		{
			SshAlgorithmCategory.KeyExchange => connection.Algorithms.KeyExchange,
			SshAlgorithmCategory.HostKey => connection.Algorithms.HostKey,
			SshAlgorithmCategory.Cipher => connection.Algorithms.CipherClientToServer,
			_ => connection.Algorithms.CompressionClientToServer,
		};

		return used == name && await SmokeClient.EchoesAsync(connection, 40_000, cancellationToken);
	}
}

/// <summary>What the middleware of the smoke server ran, in order.</summary>
internal sealed class MiddlewareTrace
{
	/// <summary>Gets what the middleware over every server context and over a context of the program's own ran.</summary>
	public ConcurrentQueue<string> Ran { get; } = new();

	/// <summary>Gets the events of sessions and files the server's middleware saw, in order.</summary>
	public ConcurrentQueue<string> Server { get; } = new();

	/// <summary>Gets the events the clients' middleware saw, in order.</summary>
	public ConcurrentQueue<string> Client { get; } = new();
}

/// <summary>Middleware over the SFTP context of the server, which the SFTP assembly declares.</summary>
internal sealed class SmokeSftpMiddleware(MiddlewareTrace trace) : ISshServerMiddleware<SshSftpMiddlewareContext>
{
	public ValueTask InvokeAsync(SshSftpMiddlewareContext context, SshMiddlewareNext<SshSftpMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Server.Enqueue("sftp " + context.Operation);

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over the SFTP context of the client.</summary>
internal sealed class SmokeSftpClientMiddleware(MiddlewareTrace trace) : ISshClientMiddleware<SshSftpClientMiddlewareContext>
{
	public ValueTask InvokeAsync(SshSftpClientMiddlewareContext context, SshMiddlewareNext<SshSftpClientMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Client.Enqueue("sftp " + context.Operation);

		return next(context, cancellationToken);
	}
}

/// <summary>A context that no library declares, derived from a stable one.</summary>
internal sealed class SmokeContext : SshRequestMiddlewareContext;

/// <summary>Middleware over the base server context, placed by its class.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SmokeAnyMiddleware(MiddlewareTrace trace) : ISshServerMiddleware<SshServerContext>
{
	public ValueTask InvokeAsync(SshServerContext context, SshMiddlewareNext<SshServerContext> next, CancellationToken cancellationToken = default)
	{
		trace.Ran.Enqueue("any");

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over the derived context, placed by its class.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SmokeDerivedMiddleware(MiddlewareTrace trace) : ISshServerMiddleware<SmokeContext>
{
	public ValueTask InvokeAsync(SmokeContext context, SshMiddlewareNext<SmokeContext> next, CancellationToken cancellationToken = default)
	{
		trace.Ran.Enqueue("derived");

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over a base of the derived context, which no block places.</summary>
internal sealed class SmokeRequestMiddleware(MiddlewareTrace trace) : ISshServerMiddleware<SshRequestMiddlewareContext>
{
	public ValueTask InvokeAsync(SshRequestMiddlewareContext context, SshMiddlewareNext<SshRequestMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Ran.Enqueue("request");

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over the stages of a session on the server, which no block places.</summary>
internal sealed class SmokeSessionMiddleware(MiddlewareTrace trace) :
	ISshServerMiddleware<SshConnectionMiddlewareContext>,
	ISshServerMiddleware<SshLoginMiddlewareContext>,
	ISshServerMiddleware<SshCommandMiddlewareContext>,
	ISshServerMiddleware<SshSubsystemMiddlewareContext>
{
	public ValueTask InvokeAsync(SshConnectionMiddlewareContext context, SshMiddlewareNext<SshConnectionMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Server.Enqueue("connection");

		return next(context, cancellationToken);
	}

	public ValueTask InvokeAsync(SshLoginMiddlewareContext context, SshMiddlewareNext<SshLoginMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Server.Enqueue("login");

		return next(context, cancellationToken);
	}

	public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Server.Enqueue("command " + context.Command);

		return next(context, cancellationToken);
	}

	public ValueTask InvokeAsync(SshSubsystemMiddlewareContext context, SshMiddlewareNext<SshSubsystemMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Server.Enqueue("subsystem " + context.SubsystemName);

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over the connect of a client, placed by its class.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SmokeConnectMiddleware(MiddlewareTrace trace) : ISshClientMiddleware<SshConnectMiddlewareContext>
{
	public ValueTask InvokeAsync(SshConnectMiddlewareContext context, SshMiddlewareNext<SshConnectMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Client.Enqueue("connect");

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware over the operations of a client, placed by its class.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SmokeOperationMiddleware(MiddlewareTrace trace) : ISshClientMiddleware<SshOperationMiddlewareContext>
{
	public ValueTask InvokeAsync(SshOperationMiddlewareContext context, SshMiddlewareNext<SshOperationMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		trace.Client.Enqueue(context.Kind.ToString());

		return next(context, cancellationToken);
	}
}

/// <summary>Middleware of both sides on a session with a command and SFTP, and a pipeline of a context of the program's own.</summary>
internal static class MiddlewareSteps
{
	public static void Register(ISshServerBuilder builder)
	{
		builder.AddMiddleware(
			SmokeServer.OWNER,
			"request",
			static provider => new SmokeRequestMiddleware(provider.GetRequiredService<MiddlewareTrace>()));
		builder.AddMiddleware(
			SmokeServer.OWNER,
			"session",
			static provider => new SmokeSessionMiddleware(provider.GetRequiredService<MiddlewareTrace>()));
		builder.AddMiddleware(
			SmokeServer.OWNER,
			"sftp",
			static provider => new SmokeSftpMiddleware(provider.GetRequiredService<MiddlewareTrace>()));
		builder.UseMiddleware(static pipeline => pipeline
			.ForAll(static all => all.Use<SmokeAnyMiddleware>())
			.For<SmokeContext>(static own => own.Use<SmokeDerivedMiddleware>()));
	}

	public static void Register(ISshClientBuilder builder, MiddlewareTrace trace)
	{
		builder.Services.AddSingleton(trace);
		builder.AddMiddleware(SmokeServer.OWNER, "sftp", new SmokeSftpClientMiddleware(trace));
		builder.UseMiddleware(static pipeline => pipeline
			.For<SshConnectMiddlewareContext>(static connects => connects.Use<SmokeConnectMiddleware>())
			.For<SshOperationMiddlewareContext>(static operations => operations.Use<SmokeOperationMiddleware>()));
	}

	public static async Task RunAsync(SmokeServer server, CancellationToken cancellationToken = default)
	{
		SmokeOutput.Section("middleware");
		await SessionAsync(server, cancellationToken);

		server.Trace.Ran.Clear();
		SmokeContext context = new()
		{
			ServerName = null,
			Items = new SshMiddlewareItems(),
			Kind = SshAuthorizationKind.GlobalRequest,
			User = new SshAuthenticatedUser { UserName = SmokeServer.USER },
		};
		SshMiddlewareResult result = await server.Middleware.For<SmokeContext>().RunAsync(
			context,
			(_, _) =>
			{
				server.Trace.Ran.Enqueue("end");

				return ValueTask.CompletedTask;
			},
			cancellationToken: cancellationToken);

		SmokeOutput.Check("a derived context is allowed", result.Outcome == SshMiddlewareOutcome.Allowed);
		SmokeOutput.Check(
			"base, derived and unplaced middleware run in order",
			server.Trace.Ran.SequenceEqual(["any", "derived", "request", "end"]));
	}

	// One connection that runs a command and makes and removes a folder. The lines name what ran, so the comparison of the output sees a change.
	private static async Task SessionAsync(SmokeServer server, CancellationToken cancellationToken = default)
	{
		await using SmokeClient client = new(server);

		// The sessions of the earlier steps passed the same middleware.
		server.Trace.Server.Clear();
		server.Trace.Client.Clear();

		await using (ISshConnection connection = await client.ConnectAsync(cancellationToken))
		{
			SmokeOutput.Check("a command runs through the middleware", await SmokeClient.EchoesAsync(connection, 1024, cancellationToken));
			await using ISshSftpClient sftp = await client.Sftp.OpenAsync(connection, cancellationToken);
			await sftp.CreateDirectoryAsync("/middleware", new SshSftpAttributes(), cancellationToken);
			await sftp.RemoveDirectoryAsync("/middleware", cancellationToken);
		}

		Report("server", server.Trace.Server, ["connection", "login", "command copy", "subsystem sftp", "sftp Create", "sftp Delete"]);
		Report("client", server.Trace.Client, ["connect", "ChannelOpen", "Command", "ChannelOpen", "Subsystem", "sftp CreateDirectory", "sftp RemoveDirectory"]);
	}

	private static void Report(string side, ConcurrentQueue<string> ran, string[] expected)
	{
		string[] names = [.. ran];
		SmokeOutput.Check($"the {side} middleware ran: {string.Join(", ", names)}", names.SequenceEqual(expected));
	}
}
