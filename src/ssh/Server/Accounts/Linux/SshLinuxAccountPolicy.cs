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
/// is ended at once; one that did lives until the login is disposed of, and its session with it. A helper that may hold a
/// session is not killed: its channel is closed, and it closes the session and ends.
/// </para>
/// <para>
/// The password checks that run at once are bounded for the server and for each client address
/// (<see cref="SshPamHelperSlots"/>). A place is held while a check runs and no longer: a helper whose password passed is
/// kept, since the session needs what the modules keep in it, and is bounded by the limits of the connections only.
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

	private readonly SshPamHelperSlots _checks = new(options.MaximumPamHelpers, options.MaximumPamHelpersPerSource);

	// The logins of each account that hold a place, by its id.
	private readonly Dictionary<string, int> _logins = new(StringComparer.Ordinal);

	public TimeSpan MinimumRefusalTime => options.MinimumRefusalTime;

	public ISshAccountLogin BeginLogin() => new Login(this);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	private sealed class Login(SshLinuxAccountPolicy policy) : ISshAccountLogin
	{
		private const string PASSWORD = "password";
		private const string NO_ACCOUNT = "There is no account of the name.";

		// access.conf(5) has LOCAL match a login without a network connection, and neither it nor pam_access(8) says what
		// one without PAM_RHOST is. A client of unknown address is named, so that it does not look like such a login; the
		// name is under a domain that never resolves (RFC 6761).
		private const string UNKNOWN_CLIENT = "unknown.invalid";
		private const string PRIVILEGED = "An account with user id 0 logs in only when it is named, by a key or Kerberos.";

		// One exchange with the helper at a time.
		private readonly SemaphoreSlim _turn = new(1, 1);
		private ISshHelperProcess? _helper;
		// Gives back the place of the check that is about to run or runs.
		private Action? _leave;
		private bool _disposed;

		// Ends of the helpers that were told to go.
		private Task _ended = Task.CompletedTask;

		// The account that was admitted, while the helper holds its session; and whether the channel was given away.
		private SshAccount? _admitted;
		private bool _running;

		// The account whose place this login holds.
		private string? _counted;

		public async ValueTask PrepareAsync(EndPoint? client, CancellationToken cancellationToken = default)
		{
			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				_leave ??= await policy._checks.EnterAsync(client, cancellationToken).ConfigureAwait(false);
				// Root: PAM needs it, and so does the session it opens.
				_helper ??= await policy.StartAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				Leave();

				throw;
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		public async ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(attempt);

			try
			{
				SshAccount? account = await policy.FindAccountAsync(attempt.UserName, cancellationToken).ConfigureAwait(false);
				string name = account?.Name ?? attempt.UserName;

				if (!SshLinuxAccountProvider.IsAccountName(name))
				{
					return new SshPasswordVerification { Reason = "The name cannot be that of an account." };
				}

				// Without one, as when nobody prepared, the check takes its place here.
				await PrepareAsync(attempt.RemoteEndPoint, cancellationToken).ConfigureAwait(false);

				// PAM is asked for every name, so that a name without an account and one of user id 0 take as long.
				SshPamMessages.Reply reply = await AskAsync(
					SshPamMessages.Kind.Authenticate, name, account?.Id ?? "", attempt.RemoteEndPoint, attempt.Password, cancellationToken)
					.ConfigureAwait(false);
				string? refusal = account is null ? NO_ACCOUNT
					: !policy._rules.AllowsLogin(account, [PASSWORD]) ? PRIVILEGED
					: Refusal(reply, "password");

				return new SshPasswordVerification
				{
					Status = refusal is null ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
					Reason = refusal,
				};
			}
			finally
			{
				// A place that was taken for a check that did not run is given back too.
				await AbandonAsync(CancellationToken.None).ConfigureAwait(false);
			}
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
				return NO_ACCOUNT;
			}

			if (!policy._rules.AllowsLogin(account, user.Methods))
			{
				return PRIVILEGED;
			}

			// Taken before PAM opens anything, and given back when the login is disposed of or not admitted.
			if (_counted is null)
			{
				if (!policy.TryTake(account.Id))
				{
					return "The account is logged in as often as it may be.";
				}

				_counted = account.Id;
			}

			SshPamMessages.Reply reply = await AskAsync(
				SshPamMessages.Kind.Admit, account.Name, account.Id, user.RemoteEndPoint, default, cancellationToken)
				.ConfigureAwait(false);

			if (reply.Outcome == SshPamMessages.Outcome.Allowed)
			{
				_admitted = account;
			}
			else
			{
				Uncount();
			}

			return Refusal(reply, "account");
		}

		// PAM tells a wrong password and a locked one by the same result (pam_authenticate(3)).
		private static string? Refusal(SshPamMessages.Reply reply, string refused) => reply.Outcome switch
		{
			SshPamMessages.Outcome.Allowed => null,
			SshPamMessages.Outcome.NoService => "The PAM service file of the server is missing.",
			SshPamMessages.Outcome.OtherUser => "PAM ended with another user than the account.",
			SshPamMessages.Outcome.AccountRefused => Refusal(reply with { Outcome = SshPamMessages.Outcome.Refused }, "account"),
			_ => string.Create(CultureInfo.InvariantCulture, $"PAM refused the {refused} with result {reply.Code}."),
		};

		public async ValueTask<SshAccountProcess> StartProcessAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(user);
			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);

				if (_running || _helper is not { } helper || _admitted is not { } account || user.Account?.Id != account.Id)
				{
					throw new IOException("There is no admitted session to start a process of.");
				}

				bool started = false;

				try
				{
					await SshPamMessages.WriteRequestAsync(
						helper.Channel, SshPamMessages.Kind.Run, policy.Service, account.Name, account.Id, "", default, cancellationToken)
						.ConfigureAwait(false);
					SshPamMessages.Reply reply = await SshPamMessages.ReadReplyAsync(helper.Channel, cancellationToken).ConfigureAwait(false);

					if (reply.Outcome != SshPamMessages.Outcome.Allowed)
					{
						throw new IOException("The process of the account was not started.");
					}

					IReadOnlyDictionary<string, string> variables =
						await SshPamMessages.ReadVariablesAsync(helper.Channel, cancellationToken).ConfigureAwait(false);
					_running = true;
					started = true;

					return new SshAccountProcess(helper.Channel, variables);
				}
				finally
				{
					if (!started)
					{
						await EndAsync(kill: false).ConfigureAwait(false);
					}
				}
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _turn.WaitAsync().ConfigureAwait(false);

			try
			{
				_disposed = true;
				await EndAsync(kill: false).ConfigureAwait(false);
				Leave();
				Uncount();

				// Waited for, those told to go before too, so that the session is closed when this returns.
				try
				{
					await _ended.WaitAsync(SshLinuxPamHelper.LongestRun + TimeSpan.FromSeconds(10)).ConfigureAwait(false);
				}
				catch (TimeoutException)
				{
					// A process cannot be ended; nothing waits for it longer.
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

				if (_running)
				{
					throw new IOException("The helper of the login takes no more requests.");
				}

				// Root: PAM needs it, and so does the session it opens.
				_helper ??= await policy.StartAsync(cancellationToken).ConfigureAwait(false);
				bool answered = false;

				try
				{
					string host = client is IPEndPoint address ? address.Address.ToString() : UNKNOWN_CLIENT;
					await SshPamMessages.WriteRequestAsync(
						_helper.Channel, kind, policy.Service, userName, userId, host, password, cancellationToken).ConfigureAwait(false);
					SshPamMessages.Reply reply = await SshPamMessages.ReadReplyAsync(_helper.Channel, cancellationToken).ConfigureAwait(false);
					answered = true;

					if (reply.Outcome != SshPamMessages.Outcome.Allowed)
					{
						// It holds no session; the next attempt has a new one.
						await EndAsync(kill: false).ConfigureAwait(false);
					}

					return reply;
				}
				finally
				{
					// An exchange left half way cannot be taken up again. A helper that was asked to admit may have opened a
					// session, which it closes when its channel ends.
					if (!answered)
					{
						await EndAsync(kill: kind == SshPamMessages.Kind.Authenticate).ConfigureAwait(false);
					}
				}
			}
			finally
			{
				Leave();
				_ = _turn.Release();
			}
		}

		// A check that does not run after all holds nothing.
		private async ValueTask AbandonAsync(CancellationToken cancellationToken)
		{
			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				Leave();
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		private void Uncount()
		{
			if (Interlocked.Exchange(ref _counted, null) is { } account)
			{
				// Given back when the processes of the login are gone, however long after nobody waits for them any more.
				_ = _ended.ContinueWith(
					_ => policy.GiveBack(account),
					CancellationToken.None,
					TaskContinuationOptions.ExecuteSynchronously,
					TaskScheduler.Default);
			}
		}

		private void Leave()
		{
			Action? leave = _leave;
			_leave = null;
			leave?.Invoke();
		}

		private async ValueTask EndAsync(bool kill)
		{
			if (_helper is not { } helper)
			{
				return;
			}

			_helper = null;
			// Kept until it has exited, so that disposing waits for it whoever told it to go.
			_ended = Task.WhenAll(_ended, helper.Exited);

			if (kill)
			{
				helper.Kill();
			}

			await helper.DisposeAsync().ConfigureAwait(false);
		}
	}

	private string Service => launcher.FindPamService(serverName);

	private bool TryTake(string account)
	{
		lock (_logins)
		{
			int held = _logins.GetValueOrDefault(account);

			if (held >= options.MaximumConnectionsPerAccount)
			{
				return false;
			}

			_logins[account] = held + 1;

			return true;
		}
	}

	private void GiveBack(string account)
	{
		lock (_logins)
		{
			if (_logins.GetValueOrDefault(account) > 1)
			{
				_logins[account]--;
			}
			else
			{
				_ = _logins.Remove(account);
			}
		}
	}

	private ValueTask<SshAccount?> FindAccountAsync(string userName, CancellationToken cancellationToken) =>
		accounts.FindAsync(userName, cancellationToken);

	private ValueTask<ISshHelperProcess> StartAsync(CancellationToken cancellationToken) =>
		launcher.StartAsync(SshLinuxPamHelper.ROLE, identity: null, serverName, cancellationToken);
}
