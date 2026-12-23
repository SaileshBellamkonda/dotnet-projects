// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Audit.Tests.Doubles;

/// <summary>A listener that serves in-memory carriers, and connects the client to them.</summary>
internal sealed class InMemoryListener : ISshServerListener, ISshServerListenerFactory, ISshCarrierConnector
{
	/// <summary>The address the server sees for every client.</summary>
	public static readonly IPEndPoint Source = new(IPAddress.Parse("192.0.2.7"), 50000);

	private readonly Channel<InMemoryCarrier> _queue = Channel.CreateUnbounded<InMemoryCarrier>();

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(InMemoryListener));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(clientEndPoint: Source, serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite(server);

		return ValueTask.FromResult<ISshCarrier>(client);
	}

	public ValueTask DisposeAsync()
	{
		_queue.Writer.TryComplete();

		return ValueTask.CompletedTask;
	}
}

/// <summary>Accepts one password for every user.</summary>
internal sealed class SinglePassword(string password) : ISshPasswordVerifier
{
	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(password) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
}

/// <summary>Allows everything but what <paramref name="denies"/> picks, on every seam.</summary>
internal sealed class Policy(
	Func<SshAuthorizationRequest, bool>? denies = null,
	Func<SshForwardingContext, bool>? deniesForwarding = null) : ISshAuthorizationPolicy, ISshPathPolicy, ISshForwardingPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(denies?.Invoke(request) == true ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(deniesForwarding?.Invoke(context) == true ? SshForwardingDecision.Deny : SshForwardingDecision.Allow);
}

/// <summary>Runs commands that end at once with status 0, except <see cref="WAIT"/>, which runs until the channel goes.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class Commands : ISshCommandHandler
{
	public const string WAIT = "wait";

	public ConcurrentQueue<string> Started { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		Started.Enqueue(command);

		return ValueTask.FromResult<ISshSessionProgram>(new Program(command == WAIT));
	}

	private sealed class Program : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Program(bool waits)
		{
			if (!waits)
			{
				_exit.TrySetResult(new SshSessionExit { ExitStatus = 0 });
			}
		}

		public Task<SshSessionExit> Completion => _exit.Task;

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_exit.TrySetCanceled();

			return ValueTask.CompletedTask;
		}
	}
}

/// <summary>Allows the one administrator.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class OnlyOps : ISshAdministrationAuthorizer
{
	public const string NAME = "ops";

	public ValueTask<bool> AuthorizeAsync(SshAdministrationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(request.Principal.Name == NAME);
}

/// <summary>The client's password, fixed.</summary>
internal sealed class FixedPassword(string password) : ISshPasswordProvider
{
	public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(password.ToCharArray());

	public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(null);
}

/// <summary>Answers every prompt with the same text.</summary>
internal sealed class FixedAnswer(string answer) : ISshPromptHandler
{
	public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<char[]>?>([.. request.Round.Prompts.Select(_ => answer.ToCharArray())]);
}

/// <summary>Asks one masked question and accepts <paramref name="answer"/>.</summary>
internal sealed class OneQuestion(string answer) : ISshInteractiveAuthenticator
{
	public async ValueTask<bool> AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<char[]> answers = await conversation.AskAsync(new SshPromptRound { Prompts = [new SshPrompt("Code: ", Echo: false)] }, cancellationToken);

		return answers[0].AsSpan().SequenceEqual(answer);
	}
}

/// <summary>Authorized keys in memory.</summary>
internal sealed class AuthorizedKeys(params SshPublicKey[] keys) : ISshAuthorizedKeyStore
{
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([.. keys.Select(static key => new SshAuthorizedKey { Key = key })]);

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>The known hosts of the client: the one server.</summary>
internal sealed class TrustedHost(SshKnownHost entry) : ISshKnownHostStore
{
	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([entry]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}
