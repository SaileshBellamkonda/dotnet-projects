// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Audit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <content>The handlers and doubles of a consumer.</content>
public sealed partial class RequestMiddlewareTests
{
	// The handlers of a consumer, which note what reached them.
	private sealed class Consumers
	{
		public ConcurrentQueue<string> Ran { get; } = new();

		public void Add(IServiceCollection services)
		{
			_ = services.AddSingleton<ISshChannelHandler>(new NotedChannels(CUSTOM, () => Ran.Enqueue(CUSTOM)));
			_ = services.AddSingleton<ISshChannelRequestHandler>(new NotedRequest(CUSTOM, PING, () => Ran.Enqueue(PING)));
			_ = services.AddSingleton<ISshGlobalRequestHandler>(new Global(() => Ran.Enqueue(GLOBAL)));
			_ = services.AddSingleton<ISshSubsystem>(new Tool(() => Ran.Enqueue("subsystem")));
		}

		private sealed class Global(Action handled) : ISshGlobalRequestHandler
		{
			public string RequestName => GLOBAL;

			public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
			{
				handled();

				return ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
			}
		}

		private sealed class Tool(Action ran) : ISshSubsystem
		{
			public string Name => SUBSYSTEM;

			public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
			{
				ran();
				await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
				await channel.Closed.ConfigureAwait(false);
			}
		}
	}

	private sealed class OwnSession(string type) : ISshServerSessionChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}

	private sealed class NotedRecorder : ISshSessionRecorder
	{
		public int Started;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref Started);

			return ValueTask.FromResult<ISshSessionRecording?>(null);
		}
	}

	private sealed class SecretRedactor : ISshCommandRedactor
	{
		public string Redact(string command) => command.Replace("hunter2", "***", StringComparison.Ordinal);
	}
}
