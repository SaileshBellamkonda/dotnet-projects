// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Holds logins to the rules of the system: PAM and the rule of the accounts with user id 0.</summary>
/// <remarks>
/// <para>
/// Each connection has one PAM helper process, started at its first password or at its login. It lives until the login is
/// disposed of, and its session with it. A helper that fails or is left is ended, and the login is refused.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshLinuxAccountPolicy(
	ISshAccountProvider accounts,
	ISshHelperProcessLauncher launcher,
	SshOperatingSystemAccountOptions options,
	string? serverName) : ISshAccountPolicy
{
	// Only for the rule of user id 0.
	private readonly SshLinuxAccountProvider _rules = new(options);

	public ISshAccountLogin BeginLogin() => new Login(this);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	private sealed class Login(SshLinuxAccountPolicy policy) : ISshAccountLogin
	{
		private const string PASSWORD = "password";

		// One exchange with the helper at a time.
		private readonly SemaphoreSlim _turn = new(1, 1);
		private ISshHelperProcess? _helper;
		private bool _disposed;

		public async ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(attempt);
			SshAccount? account = await policy.FindAccountAsync(attempt.UserName, cancellationToken).ConfigureAwait(false);
			string name = account?.Name ?? attempt.UserName;

			if (!SshLinuxAccountProvider.IsAccountName(name))
			{
				return new SshPasswordVerification();
			}

			// PAM is asked for every name, so that a name without an account and one of user id 0 take as long.
			SshPamMessages.Reply reply = await AskAsync(
				SshPamMessages.Kind.Authenticate, name, account?.Id ?? "", attempt.RemoteEndPoint, attempt.Password, cancellationToken)
				.ConfigureAwait(false);
			bool accepted = reply.Outcome == SshPamMessages.Outcome.Allowed && account is not null
				&& policy._rules.AllowsLogin(account, [PASSWORD]);

			return new SshPasswordVerification { Status = accepted ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected };
		}

		// A password is not changed through this server yet.
		public ValueTask<SshPasswordVerification> ChangeAsync(
			SshPasswordAttempt attempt,
			ReadOnlyMemory<char> newPassword,
			CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification());

		public async ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(user);

			if (user.Account is not { } account)
			{
				return "There is no account of the name.";
			}

			if (!policy._rules.AllowsLogin(account, user.Methods))
			{
				return "An account with user id 0 logs in only when it is named, by a key or Kerberos.";
			}

			SshPamMessages.Reply reply = await AskAsync(
				SshPamMessages.Kind.Admit, account.Name, account.Id, user.RemoteEndPoint, default, cancellationToken)
				.ConfigureAwait(false);

			return reply.Outcome switch
			{
				SshPamMessages.Outcome.Allowed => null,
				SshPamMessages.Outcome.NoService => "The PAM service file of the server is missing.",
				SshPamMessages.Outcome.OtherUser => "PAM ended with another user than the account.",
				_ => string.Create(CultureInfo.InvariantCulture, $"PAM refused the account with result {reply.Code}."),
			};
		}

		public async ValueTask DisposeAsync()
		{
			await _turn.WaitAsync().ConfigureAwait(false);

			try
			{
				_disposed = true;
				await EndAsync(kill: false).ConfigureAwait(false);
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		private async Task<SshPamMessages.Reply> AskAsync(
			SshPamMessages.Kind kind,
			string userName,
			string userId,
			EndPoint? client,
			ReadOnlyMemory<char> password,
			CancellationToken cancellationToken)
		{
			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				// Root: PAM needs it, and so does the session it opens.
				_helper ??= await policy.StartAsync(cancellationToken).ConfigureAwait(false);
				bool answered = false;

				try
				{
					string host = client is IPEndPoint address ? address.Address.ToString() : "";
					await SshPamMessages.WriteRequestAsync(
						_helper.Channel, kind, policy.Service, userName, userId, host, password, cancellationToken).ConfigureAwait(false);
					SshPamMessages.Reply reply = await SshPamMessages.ReadReplyAsync(_helper.Channel, cancellationToken).ConfigureAwait(false);
					answered = true;

					return reply;
				}
				finally
				{
					// An exchange left half way cannot be taken up again.
					if (!answered)
					{
						await EndAsync(kill: true).ConfigureAwait(false);
					}
				}
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		private async ValueTask EndAsync(bool kill)
		{
			if (_helper is not { } helper)
			{
				return;
			}

			_helper = null;

			if (kill)
			{
				helper.Kill();
			}

			await helper.DisposeAsync().ConfigureAwait(false);
		}
	}

	private string Service => launcher.FindPamService(serverName);

	private ValueTask<SshAccount?> FindAccountAsync(string userName, CancellationToken cancellationToken) =>
		accounts.FindAsync(userName, cancellationToken);

	private ValueTask<ISshHelperProcess> StartAsync(CancellationToken cancellationToken) =>
		launcher.StartAsync(SshLinuxPamHelper.ROLE, identity: null, serverName, cancellationToken);
}
