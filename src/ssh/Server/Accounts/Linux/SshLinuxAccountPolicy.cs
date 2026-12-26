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
/// Each connection has one PAM helper process at most, started at a password or at the login. One that did not get through
/// is ended at once; one that did lives until the login is disposed of, and its session with it. The helpers that
/// passwords keep before a login are bounded in number for the server. A helper that may hold a session is not killed: its
/// channel is closed, and it closes the session and ends.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
internal sealed class SshLinuxAccountPolicy(
	ISshAccountProvider accounts,
	ISshHelperProcessLauncher launcher,
	SshOperatingSystemAccountOptions options,
	string? serverName) : ISshAccountPolicy
{
	// Only for the rule of user id 0.
	private readonly SshLinuxAccountProvider _rules = new(options);

	// Held by a helper that a password started, until its connection logs in or the helper ends.
	private readonly SemaphoreSlim _beforeLogin = new(Math.Max(1, options.MaximumPamHelpers));

	public TimeSpan MinimumRefusalTime => options.MinimumRefusalTime;

	public ISshAccountLogin BeginLogin() => new Login(this);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	private sealed class Login(SshLinuxAccountPolicy policy) : ISshAccountLogin
	{
		private const string PASSWORD = "password";

		// One exchange with the helper at a time.
		private readonly SemaphoreSlim _turn = new(1, 1);
		private ISshHelperProcess? _helper;
		private bool _counted;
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
				// Waited for, so that the session is closed when this returns.
				if (await EndAsync(kill: false).ConfigureAwait(false) is { } ended)
				{
					try
					{
						await ended.WaitAsync(SshLinuxPamHelper.CloseTime + TimeSpan.FromSeconds(10)).ConfigureAwait(false);
					}
					catch (TimeoutException)
					{
						// Its process cannot be ended; nothing waits for it longer.
					}
				}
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
				if (_helper is null)
				{
					if (kind == SshPamMessages.Kind.Authenticate)
					{
						await policy._beforeLogin.WaitAsync(cancellationToken).ConfigureAwait(false);
						_counted = true;
					}

					try
					{
						// Root: PAM needs it, and so does the session it opens.
						_helper = await policy.StartAsync(cancellationToken).ConfigureAwait(false);
					}
					catch
					{
						Uncount();

						throw;
					}
				}

				bool answered = false;

				try
				{
					string host = client is IPEndPoint address ? address.Address.ToString() : "";
					await SshPamMessages.WriteRequestAsync(
						_helper.Channel, kind, policy.Service, userName, userId, host, password, cancellationToken).ConfigureAwait(false);
					SshPamMessages.Reply reply = await SshPamMessages.ReadReplyAsync(_helper.Channel, cancellationToken).ConfigureAwait(false);
					answered = true;

					if (reply.Outcome != SshPamMessages.Outcome.Allowed)
					{
						// It holds no session; the next attempt has a new one.
						_ = await EndAsync(kill: false).ConfigureAwait(false);
					}
					else if (kind == SshPamMessages.Kind.Admit)
					{
						// Its connection is logged in.
						Uncount();
					}

					return reply;
				}
				finally
				{
					// An exchange left half way cannot be taken up again. A helper that was asked to admit may have opened a
					// session, which it closes when its channel ends.
					if (!answered)
					{
						_ = await EndAsync(kill: kind == SshPamMessages.Kind.Authenticate).ConfigureAwait(false);
					}
				}
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		private void Uncount()
		{
			if (_counted)
			{
				_counted = false;
				_ = policy._beforeLogin.Release();
			}
		}

		// Gives the end of the process, when there was one.
		private async ValueTask<Task?> EndAsync(bool kill)
		{
			if (_helper is not { } helper)
			{
				return null;
			}

			_helper = null;

			if (kill)
			{
				helper.Kill();
			}

			await helper.DisposeAsync().ConfigureAwait(false);
			Uncount();

			return helper.Exited;
		}
	}

	private string Service => launcher.FindPamService(serverName);

	private ValueTask<SshAccount?> FindAccountAsync(string userName, CancellationToken cancellationToken) =>
		accounts.FindAsync(userName, cancellationToken);

	private ValueTask<ISshHelperProcess> StartAsync(CancellationToken cancellationToken) =>
		launcher.StartAsync(SshLinuxPamHelper.ROLE, identity: null, serverName, cancellationToken);
}
