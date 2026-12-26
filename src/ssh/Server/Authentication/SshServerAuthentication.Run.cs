// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Authentication;

// Specification: RFC 4252 section 5.
internal sealed partial class SshServerAuthentication
{
	/// <summary>What one connection has come to.</summary>
	/// <remarks>Specification: RFC 4252 section 5.</remarks>
	private sealed class Run(
		ISshAuthorityConversation conversation,
		ReadOnlyMemory<byte> sessionId,
		IDisposable? keyExchangeState,
		Action<SshAuthenticatedUser>? accepted,
		ISshAuditRecorder? audit)
	{
		private string? _userName;
		private string? _serviceName;

		public ISshAuthorityConversation Conversation => conversation;

		public ReadOnlyMemory<byte> SessionId => sessionId;

		public IDisposable? KeyExchangeState => keyExchangeState;

		public EndPoint? RemoteEndPoint => conversation.RemoteEndPoint;

		public Action<SshAuthenticatedUser>? Accepted => accepted;

		public ISshAuditRecorder? Audit => audit;

		/// <summary>Gets or sets a request that was read while the one before it ran.</summary>
		public SshMessage? Next { get; set; }

		public SshAuthenticationRequirement? Requirement { get; set; }

		/// <summary>Gets or sets the user that methods named, where the requests name none.</summary>
		public string? Named { get; set; }

		/// <summary>Gets or sets whether the user is kept out as an administrator; <see langword="null"/> until asked.</summary>
		public bool? Refused { get; set; }

		public List<string> History { get; } = [];

		public HashSet<string> Fingerprints { get; } = new(StringComparer.Ordinal);

		public List<SshAuthorizedKeyOption> Options { get; } = [];

		public List<SshPublicKey> Keys { get; } = [];

		public int Failures { get; set; }

		public int Queries { get; set; }

		public int Answered { get; set; }

		/// <summary>Drops what was passed when the user or the service is another one than before.</summary>
		public void Name(SshAuthenticationRequest request)
		{
			// Gap AUT-G5.
			if (request.UserName != _userName || request.ServiceName != _serviceName)
			{
				_userName = request.UserName;
				_serviceName = request.ServiceName;
				Reset();
			}
		}

		public void Reset()
		{
			Requirement = null;
			Refused = null;
			Named = null;
			History.Clear();
			Fingerprints.Clear();
			Options.Clear();
			Keys.Clear();
		}

		public SshAuthenticationAttempt Attempt(SshAuthenticationRequest request) => new()
		{
			RemoteEndPoint = RemoteEndPoint,
			UserName = request.UserName,
			Method = request.MethodName,
			IsQuery = IsQuery(request),
		};
	}
}
