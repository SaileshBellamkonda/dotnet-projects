// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>The authorized keys of a consumer, in memory, recording every user it is asked about.</summary>
internal sealed class MemoryKeyStore : ISshAuthorizedKeyStore
{
	private readonly ConcurrentDictionary<string, ConcurrentQueue<SshAuthorizedKey>> _keys = new();

	public ConcurrentQueue<string> Lookups { get; } = new();

	public MemoryKeyStore With(string user, params TestKey[] keys) => With(user, [.. keys.Select(static key => key.PublicKey)]);

	public MemoryKeyStore With(string user, params SshPublicKey[] keys)
	{
		foreach (SshPublicKey key in keys)
		{
			_keys.GetOrAdd(user, static _ => new ConcurrentQueue<SshAuthorizedKey>()).Enqueue(new SshAuthorizedKey { Key = key });
		}

		return this;
	}

	/// <summary>Lists a key with its restrictions.</summary>
	public MemoryKeyStore With(string user, TestKey key, params SshAuthorizedKeyOption[] options)
	{
		_keys.GetOrAdd(user, static _ => new ConcurrentQueue<SshAuthorizedKey>()).Enqueue(new SshAuthorizedKey { Key = key.PublicKey, Options = options });

		return this;
	}

	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		Lookups.Enqueue(userName);

		return ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>(_keys.TryGetValue(userName, out ConcurrentQueue<SshAuthorizedKey>? keys) ? [.. keys] : []);
	}

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>The known host keys of a consumer's client, recording every host it is asked about.</summary>
internal sealed class MemoryKnownHosts(params SshKnownHost[] entries) : ISshKnownHostStore
{
	public ConcurrentQueue<string> Lookups { get; } = new();

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default)
	{
		Lookups.Enqueue(hostName);

		return ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([.. entries.Where(entry => entry.HostName == hostName && entry.Port == port)]);
	}

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>A password store of a consumer, recording what reaches it.</summary>
internal sealed class PasswordStore : ISshPasswordVerifier
{
	public ConcurrentDictionary<string, string> Passwords { get; } = new();

	public ConcurrentDictionary<string, bool> Expired { get; } = new();

	public bool PermitsChanges { get; init; } = true;

	public int MinimumLength { get; init; }

	/// <summary>Gets the users and passwords of every check and change, and the buffer that held the password.</summary>
	public ConcurrentQueue<(string User, string Password, ReadOnlyMemory<char> Buffer)> Attempts { get; } = new();

	public PasswordStore With(string user, string password)
	{
		Passwords[user] = password;

		return this;
	}

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
	{
		if (!Matches(attempt))
		{
			return Answer(SshPasswordStatus.Rejected);
		}

		return Expired.ContainsKey(attempt.UserName)
			? Answer(SshPasswordStatus.ChangeRequired, "Your password has expired.")
			: Answer(SshPasswordStatus.Accepted);
	}

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default)
	{
		if (!Matches(attempt) || !PermitsChanges)
		{
			return Answer(SshPasswordStatus.Rejected);
		}

		if (newPassword.Length < MinimumLength)
		{
			return Answer(SshPasswordStatus.ChangeRequired, "The new password is too short.");
		}

		Passwords[attempt.UserName] = newPassword.ToString();
		Expired.TryRemove(attempt.UserName, out _);

		return Answer(SshPasswordStatus.Accepted);
	}

	private static ValueTask<SshPasswordVerification> Answer(SshPasswordStatus status, string? prompt = null) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = status, Prompt = prompt });

	private bool Matches(SshPasswordAttempt attempt)
	{
		string password = attempt.Password.ToString();
		Attempts.Enqueue((attempt.UserName, password, attempt.Password));

		return Passwords.TryGetValue(attempt.UserName, out string? stored) && stored == password;
	}
}

/// <summary>Says which methods each user needs.</summary>
internal sealed class Requirements(Func<string, SshAuthenticationRequirement> of) : ISshAuthenticationPolicy
{
	/// <summary>Every user passes these methods, one after the other.</summary>
	public static Requirements Sequence(params string[] methods) => new(_ => new SshAuthenticationRequirement { Sequences = [methods] });

	public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(of(userName));
}

/// <summary>The rules of a consumer for host-based logins, recording what it is asked.</summary>
internal sealed class HostRules(Func<SshHostBasedAttempt, bool> admits) : ISshHostBasedVerifier
{
	public ConcurrentQueue<SshHostBasedAttempt> Attempts { get; } = new();

	public ValueTask<bool> VerifyAsync(SshHostBasedAttempt attempt, CancellationToken cancellationToken = default)
	{
		Attempts.Enqueue(attempt);

		return ValueTask.FromResult(admits(attempt));
	}
}

/// <summary>Holds keyboard-interactive conversations the way a test says.</summary>
internal sealed class Prompter(Func<ISshInteractiveConversation, CancellationToken, ValueTask<bool>> converse) : ISshInteractiveAuthenticator
{
	/// <summary>Asks one masked question and accepts <paramref name="answer"/>.</summary>
	public static Prompter Code(string answer) => new(async (conversation, cancellationToken) =>
		new string((await AskAsync(conversation, cancellationToken, "Code: ").ConfigureAwait(false))[0]) == answer);

	/// <summary>Asks one round of masked prompts.</summary>
	public static ValueTask<IReadOnlyList<char[]>> AskAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken, params string[] prompts) =>
		conversation.AskAsync(new SshPromptRound { Prompts = [.. prompts.Select(static text => new SshPrompt(text, Echo: false))] }, cancellationToken);

	public ValueTask<bool> AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken = default) =>
		converse(conversation, cancellationToken);
}

/// <summary>Keeps the audit events of the server.</summary>
internal sealed class AuditRecorder : ISshAuditSink
{
	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public IEnumerable<SshAuditEvent> Authentications => Events.Where(static entry => entry.Type == SshAuditEventTypes.AUTHENTICATION);

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}
}
