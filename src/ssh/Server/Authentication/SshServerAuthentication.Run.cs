// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Accounts;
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
		SshAuthenticationBinding binding,
		Action<SshAuthenticatedUser>? accepted,
		ISshAuditRecorder? audit)
	{
		private string? _userName;
		private string? _serviceName;

		public ISshAuthorityConversation Conversation => conversation;

		public SshAuthenticationBinding Binding => binding;

		public EndPoint? RemoteEndPoint => binding.ReportedRemoteEndPoint;

		public Action<SshAuthenticatedUser>? Accepted => accepted;

		public ISshAuditRecorder? Audit => audit;

		/// <summary>Gets or sets a request that was read while the one before it ran.</summary>
		public SshMessage? Next { get; set; }

		public SshAuthenticationRequirement? Requirement { get; set; }

		/// <summary>Gets or sets the user that methods named, where the requests name none.</summary>
		public string? Named { get; set; }

		/// <summary>Gets or sets whether the user is kept out as an administrator; <see langword="null"/> until asked.</summary>
		public bool? Refused { get; set; }

		// Set when it is refused only because it could not be judged.
		public bool RefusalUnchecked { get; set; }

		/// <summary>Gets or sets when the client last said something for the request that runs.</summary>
		public long Heard { get; set; }

		/// <summary>Gets or sets the account of the name, once it was looked up.</summary>
		public SshAccount? Account { get; set; }

		/// <summary>Gets or sets whether the account of the name was looked up.</summary>
		public bool LookedUp { get; set; }

		// Set when the lookup did not answer, which is not the same as no account.
		public bool LookupFailed { get; set; }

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
			RefusalUnchecked = false;
			Named = null;
			Account = null;
			LookedUp = false;
			LookupFailed = false;
			History.Clear();
			Fingerprints.Clear();
			Options.Clear();
			Keys.Clear();
		}

		public SshAuthenticationAttempt Attempt(SshAuthenticationRequest request) => new()
		{
			RemoteEndPoint = RemoteEndPoint,
			// The spelling of the system, so that another one does not count apart.
			UserName = Account?.Name ?? request.UserName,
			Method = request.MethodName,
			IsQuery = IsQuery(request),
		};
	}
}
