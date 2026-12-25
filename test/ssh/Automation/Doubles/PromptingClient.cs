// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Automation.Doubles;

/// <summary>
/// A client library with a session recorder, connected in memory to a server that asks for a password on a session
/// channel.
/// </summary>
internal sealed class PromptingClient : IAsyncDisposable
{
	private const string OWNER = "tests";

	private readonly PeerSshServer _server = new();
	private readonly InMemoryCarrierConnector _connector = new();
	private readonly Prompt _prompt;
	private ServiceProvider? _provider;
	private ISshConnection? _connection;

	private PromptingClient(int answerLength, string afterAnswer)
	{
		_prompt = new Prompt(answerLength, afterAnswer);
		_server.ChannelHandlers.Add(_prompt);
	}

	public ISshChannel Channel { get; private set; } = null!;

	public CapturingRecorder Recorder { get; } = new();

	/// <summary>Gets what the server read as the answer to its prompt.</summary>
	public Task<string> Answer => _prompt.Answer;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns and disposes it.")]
	public static async Task<PromptingClient> ConnectAsync(int answerLength, string afterAnswer, ILogger logger, CancellationToken cancellationToken)
	{
		PromptingClient client = new(answerLength, afterAnswer);
		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(new OneLogger(logger));
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, client._connector));
		builder.ConfigureAuthentication(static authentication => authentication.UseHostKeyVerifier(OWNER, new TrustsEveryHost()));
		builder.ConfigureObservability(observability => observability.UseSessionRecorder(OWNER, client.Recorder));
		client._provider = services.BuildServiceProvider();

		Task serving = client.ServeAsync(cancellationToken);
		client._connection = await client._provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = PeerSshServer.HOST,
				Port = 22,
				UserName = PeerSshServer.USER,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new Password())] },
			},
			cancellationToken);
		await serving;
		client.Channel = await client._connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return client;
	}

	public async ValueTask DisposeAsync()
	{
		if (_connection is not null)
		{
			await _connection.DisposeAsync();
		}

		if (_provider is not null)
		{
			await _provider.DisposeAsync();
		}

		await _server.DisposeAsync();
	}

	private async Task ServeAsync(CancellationToken cancellationToken) =>
		await _server.AcceptAsync(await _connector.AcceptAsync(cancellationToken), cancellationToken);

	/// <summary>Keeps everything it is handed as text.</summary>
	internal sealed class CapturingRecorder : ISshSessionRecorder, ISshSessionRecording
	{
		private readonly StringBuilder _text = new();

		public string Text
		{
			get
			{
				lock (_text)
				{
					return _text.ToString();
				}
			}
		}

		public bool RecordsInput => true;

		public bool RecordsUnechoedInput => true;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default)
		{
			Append(context.Command);

			return ValueTask.FromResult<ISshSessionRecording?>(this);
		}

		public ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => Keep(data);

		public ValueTask WriteInputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => Keep(data);

		public ValueTask WriteResizeAsync(uint columns, uint rows, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitStatusAsync(uint exitStatus, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitSignalAsync(string signalName, CancellationToken cancellationToken = default)
		{
			Append(signalName);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private ValueTask Keep(ReadOnlyMemory<byte> data)
		{
			Append(Encoding.UTF8.GetString(data.Span));

			return ValueTask.CompletedTask;
		}

		private void Append(string? text)
		{
			lock (_text)
			{
				_text.Append(text);
			}
		}
	}

	private sealed class Prompt(int answerLength, string afterAnswer) : ISshChannelHandler
	{
		private readonly TaskCompletionSource<string> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string ChannelType => "session";

		public Task<string> Answer => _answer.Task;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			await channel.Stream.WriteAsync("Password:"u8.ToArray(), cancellationToken);
			byte[] answer = new byte[answerLength];
			await channel.Stream.ReadExactlyAsync(answer, cancellationToken);
			_answer.SetResult(Encoding.UTF8.GetString(answer));
			await channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(afterAnswer), cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}
	}

	private sealed class OneLogger(ILogger logger) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => logger;

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

		public void Dispose()
		{
		}
	}

	private sealed class Password : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PeerSshServer.PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class TrustsEveryHost : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
