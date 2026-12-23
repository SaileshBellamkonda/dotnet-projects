// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>Takes <see cref="PolicyServer.PASSWORD"/> from any user and notes who was looked up.</summary>
internal sealed class AnyUserPassword : ISshPasswordVerifier
{
	public ConcurrentQueue<string> Lookups { get; } = new();

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
	{
		Lookups.Enqueue("password");

		return ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(PolicyServer.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});
	}

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
}

/// <summary>Holds the keys of <see cref="PolicyServer.USER"/> as the test gives them.</summary>
internal sealed class KeyStore(params SshAuthorizedKey[] keys) : ISshAuthorizedKeyStore
{
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>(userName == PolicyServer.USER ? keys : []);

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not written by these tests.");

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not written by these tests.");
}

/// <summary>Keeps every audit event.</summary>
internal sealed class RecordingSink : ISshAuditSink
{
	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}
}

/// <summary>
/// Notes each command and shell started. A shell and the command <see cref="WAIT"/> run until disposed and write
/// nothing; any other command ends at once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class RecordedCommands : ISshCommandHandler, ISshShellHandler
{
	public const string WAIT = "wait";
	public const string SHELL = "shell";

	public ConcurrentQueue<string> Started { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		Started.Enqueue(command);

		return ValueTask.FromResult<ISshSessionProgram>(new Program(session, waits: command == WAIT));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default)
	{
		Started.Enqueue(SHELL);

		return ValueTask.FromResult<ISshSessionProgram>(new Program(session, waits: true));
	}

	private sealed class Program : ISshSessionProgram
	{
		private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Program(ISshServerSession session, bool waits) => Completion = RunAsync(session, waits);

		public Task<SshSessionExit> Completion { get; }

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_disposed.TrySetResult();

			return ValueTask.CompletedTask;
		}

		private async Task<SshSessionExit> RunAsync(ISshServerSession session, bool waits)
		{
			await Task.Yield();

			if (waits)
			{
				await _disposed.Task;
			}
			else
			{
				await session.Channel.CompleteWritesAsync();
			}

			return new SshSessionExit { ExitStatus = 0 };
		}
	}
}

/// <summary>Answers each held request as the test says, one answer per request.</summary>
internal sealed class GatedApprover : ISshApprover
{
	private readonly ConcurrentQueue<Held> _held = new();

	public int Calls => _held.Count;

	/// <summary>Gets the held request of the given number, from 0.</summary>
	public Held this[int index] => _held.ElementAt(index);

	public async ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
	{
		Held held = new(request, cancellationToken);
		_held.Enqueue(held);

		return await held.Answer.Task.WaitAsync(cancellationToken);
	}

	internal sealed class Held(SshApprovalRequest request, CancellationToken cancellationToken)
	{
		public SshApprovalRequest Request { get; } = request;

		/// <summary>Gets the token the server cancels when the answer can no longer count.</summary>
		public CancellationToken Cancelled { get; } = cancellationToken;

		public TaskCompletionSource<SshApproval> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void Accept(string approver = "bob") => Answer.TrySetResult(new SshApproval { Approved = true, Approver = approver });
	}
}

/// <summary>Answers any name with each of the addresses in turn, and then with the last one.</summary>
internal sealed class ScriptedResolver(params IPAddress[] answers) : ISshNameResolver
{
	public ConcurrentQueue<string> Names { get; } = new();

	public ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string name, CancellationToken cancellationToken = default)
	{
		Names.Enqueue(name);

		return ValueTask.FromResult<IReadOnlyList<IPAddress>>([answers[Math.Min(Names.Count, answers.Length) - 1]]);
	}
}

/// <summary>Records every question and answers with <paramref name="answer"/>.</summary>
internal sealed class SpyPolicy(SshAuthorizationDecision answer) : ISshAuthorizationPolicy, ISshPathPolicy, ISshForwardingPolicy
{
	public ConcurrentQueue<SshAuthorizationRequest> Requests { get; } = new();

	public ConcurrentQueue<SshPathRequest> Paths { get; } = new();

	public ConcurrentQueue<SshForwardingContext> Forwardings { get; } = new();

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Enqueue(request);

		return ValueTask.FromResult(answer);
	}

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default)
	{
		Paths.Enqueue(request);

		return ValueTask.FromResult(answer);
	}

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
	{
		Forwardings.Enqueue(context);

		return ValueTask.FromResult(answer == SshAuthorizationDecision.Allow ? SshForwardingDecision.Allow : SshForwardingDecision.Abstain);
	}
}

/// <summary>Allows logging in and the named subsystem, and nothing else.</summary>
internal sealed class LoginAndSubsystem(string? subsystem = null) : ISshAuthorizationPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(
			request.Kind == SshAuthorizationKind.Login || request.ChannelType == "session" && (request.RequestName is null || request.Target == subsystem && subsystem is not null)
				? SshAuthorizationDecision.Allow
				: SshAuthorizationDecision.Abstain);
}

/// <summary>Short forms for the rules of the tests.</summary>
internal static class Rules
{
	public static SshAccessPolicyOptions Session(this SshAccessPolicyOptions options, SshSessionAccessKind kind, string? value = null, SshAccessRuleEffect effect = SshAccessRuleEffect.Allow)
	{
		options.Sessions.Add(new SshSessionAccessRule { Effect = effect, Kind = kind, Value = value });

		return options;
	}

	public static SshAccessPolicyOptions Forward(this SshAccessPolicyOptions options, string? network = null, SshAccessRuleEffect effect = SshAccessRuleEffect.Allow, SshForwardingOperation operation = SshForwardingOperation.Connect)
	{
		options.Forwarding.Add(new SshForwardingAccessRule { Effect = effect, Operation = operation, Network = network });

		return options;
	}

	public static SshAccessPolicyOptions Path(this SshAccessPolicyOptions options, string folder, SshAccessRuleEffect effect = SshAccessRuleEffect.Allow, params SshPathOperation[] operations)
	{
		SshPathAccessRule rule = new() { Effect = effect, Folder = folder };

		foreach (SshPathOperation operation in operations)
		{
			rule.Operations.Add(operation);
		}

		options.Paths.Add(rule);

		return options;
	}

	/// <summary>Allows logging in, shells and every command.</summary>
	public static SshAccessPolicyOptions Sessions(this SshAccessPolicyOptions options) =>
		options.Session(SshSessionAccessKind.Login).Session(SshSessionAccessKind.Shell).Session(SshSessionAccessKind.Command);
}
