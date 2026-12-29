// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A request on a session channel as it arrived at the server.</summary>
internal sealed record ReceivedRequest(string Name, byte[] Data, bool WantReply);

/// <summary>
/// The server side of a session: it accepts <c>session</c> channels and keeps their requests, and the test acts as the
/// program on the accepted channel (RFC 4254 section 6).
/// </summary>
internal sealed class ProgramDouble : ISshChannelHandler
{
	private static readonly string[] _requestNames =
	[
		SshSessionRequestNames.PSEUDO_TERMINAL,
		SshSessionRequestNames.ENVIRONMENT,
		SshSessionRequestNames.SHELL,
		SshSessionRequestNames.EXEC,
		SshSessionRequestNames.WINDOW_CHANGE,
		SshSessionRequestNames.SIGNAL,
		SshSessionRequestNames.BREAK,
	];

	private readonly Channel<ISshChannel> _channels = System.Threading.Channels.Channel.CreateUnbounded<ISshChannel>();
	private readonly Channel<ReceivedRequest> _requests = System.Threading.Channels.Channel.CreateUnbounded<ReceivedRequest>();

	/// <summary>Gets which requests are answered with success; all of them by default.</summary>
	public Func<ReceivedRequest, bool> Accepts { get; init; } = static _ => true;

	/// <summary>Gets what the program does before a request on its channel is answered.</summary>
	public Func<ISshChannel, ReceivedRequest, CancellationToken, Task>? BeforeAnswer { get; init; }

	/// <summary>Gets the subsystems the server offers.</summary>
	public IReadOnlyList<ISshSubsystem> Subsystems { get; init; } = [];

	public string ChannelType => SshChannelTypes.SESSION;

	/// <summary>Sets a connection of the server up to serve sessions with this program.</summary>
	public void Configure(SshConnectionOptions options)
	{
		options.ChannelHandlers = [this];
		options.ChannelRequestHandlers = [.. _requestNames.Select(name => new Requests(this, name))];
		options.Subsystems = Subsystems;
	}

	/// <summary>Gets the server end of the next channel the client opened.</summary>
	public ValueTask<ISshChannel> NextChannelAsync(CancellationToken cancellationToken) => _channels.Reader.ReadAsync(cancellationToken);

	/// <summary>Gets the next request that arrived.</summary>
	public ValueTask<ReceivedRequest> NextRequestAsync(CancellationToken cancellationToken) => _requests.Reader.ReadAsync(cancellationToken);

	/// <summary>Takes the requests that arrived and were not yet taken.</summary>
	public List<ReceivedRequest> TakeRequests()
	{
		List<ReceivedRequest> requests = [];

		while (_requests.Reader.TryRead(out ReceivedRequest? request))
		{
			requests.Add(request);
		}

		return requests;
	}

	/// <summary>Gets the requests that arrived before the one of the name, and that one as the last.</summary>
	public async Task<List<ReceivedRequest>> RequestsUpToAsync(string name, CancellationToken cancellationToken)
	{
		List<ReceivedRequest> requests = [];

		do
		{
			requests.Add(await NextRequestAsync(cancellationToken));
		}
		while (requests[^1].Name != name);

		return requests;
	}

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
		await _channels.Writer.WriteAsync(channel, cancellationToken);
		await channel.Closed.WaitAsync(cancellationToken);
	}

	private sealed class Requests(ProgramDouble program, string name) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => name;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			ReceivedRequest received = new(request.Name, request.Data.ToArray(), request.WantReply);
			await program._requests.Writer.WriteAsync(received, cancellationToken);

			if (program.BeforeAnswer is not null)
			{
				await program.BeforeAnswer(channel, received, cancellationToken);
			}

			return program.Accepts(received);
		}
	}
}

/// <summary>A subsystem that writes back what it reads and closes after the end of its input.</summary>
internal sealed class EchoingSubsystem(string name) : ISshSubsystem
{
	public string Name => name;

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		await using ISshChannel channel = await request.AcceptAsync(cancellationToken);
		await channel.Stream.CopyToAsync(channel.Stream, cancellationToken);
		await channel.CompleteWritesAsync(cancellationToken);
	}
}
