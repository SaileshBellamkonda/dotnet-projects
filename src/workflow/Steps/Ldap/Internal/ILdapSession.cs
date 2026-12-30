// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>The calls the steps make to a directory. The real one speaks LDAP; a test answers in its place.</summary>
internal interface ILdapSession : IDisposable
{
	/// <summary>Searches.</summary>
	Task<LdapReply> SearchAsync(string baseDn, LdapSearchScopeV1 scope, string filter, IReadOnlyList<string> attributes, int sizeLimit, CancellationToken cancellationToken);

	/// <summary>Adds an entry.</summary>
	Task<LdapReply> AddAsync(string dn, IReadOnlyList<LdapChange> attributes, CancellationToken cancellationToken);

	/// <summary>Changes an entry, all changes or none.</summary>
	Task<LdapReply> ModifyAsync(string dn, IReadOnlyList<LdapChange> changes, CancellationToken cancellationToken);

	/// <summary>Moves an entry, which keeps its relative name.</summary>
	Task<LdapReply> MoveAsync(string dn, string newParentDn, string relativeDn, CancellationToken cancellationToken);
}

/// <summary>The kind of a change.</summary>
internal enum LdapChangeKind
{
	Add,
	Delete,
	Replace,
}

/// <summary>A change of one attribute.</summary>
internal sealed record LdapChange(string Name, LdapChangeKind Kind, IReadOnlyList<string> Values);

/// <summary>An entry as the server sent it.</summary>
internal sealed record LdapRecord(string Dn, IReadOnlyDictionary<string, IReadOnlyList<byte[]>> Attributes);

/// <summary>An answer of the server. The message is text of the server and is redacted before it goes anywhere.</summary>
internal sealed record LdapReply(int Code, string Message, IReadOnlyList<LdapRecord> Entries)
{
	public const int SUCCESS = 0;
	public const int SIZE_LIMIT_EXCEEDED = 4;
	public const int NO_SUCH_OBJECT = 32;
	public const int INVALID_CREDENTIALS = 49;
}

/// <summary>Where and how to sign in.</summary>
internal sealed record LdapSettings
{
	public required string Host { get; init; }

	public required int Port { get; init; }

	public required LdapTlsMode Tls { get; init; }

	public required string UserName { get; init; }

	public required string Password { get; init; }

	public string? CertificateDirectory { get; init; }

	public required TimeSpan Timeout { get; init; }

	// The password must not be printed with the record
	private bool PrintMembers(System.Text.StringBuilder builder)
	{
		_ = builder.Append("Host = ").Append(Host).Append(", Port = ").Append(Port);
		return true;
	}
}

/// <summary>How a connection is protected.</summary>
internal enum LdapTlsMode
{
	Ldaps,
	StartTls,
	None,
}

/// <summary>A failure to reach the server or to sign in. The message can hold text of the server.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "It is made in two places, with a reason and a message.")]
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "It never leaves the library.")]
internal sealed class LdapSessionException(ConnectionFailureReason reason, string message) : Exception(message)
{
	public ConnectionFailureReason Reason { get; } = reason;
}

/// <summary>Opens signed in sessions.</summary>
internal sealed class LdapSessions
{
	/// <summary>Gets or sets how a session is opened. A test puts its fake here.</summary>
	public Func<LdapSettings, CancellationToken, Task<ILdapSession>> OpenAsync { get; set; } = LdapSession.OpenAsync;
}
