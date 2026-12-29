// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts.Linux;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Holds logins to the rules of Windows and gives each admitted login the token of its account.</summary>
/// <remarks>
/// <para>
/// A password is checked by LogonUserEx, whose token the login keeps. A login by key, certificate or Kerberos gets a
/// service-for-user token. Every login is then held against the account database (<see cref="SshWindowsAccountChecks"/>).
/// A member of the local administrators logs in only when the settings name it, by a key or Kerberos, and with a limited
/// token.
/// </para>
/// <para>
/// The password checks that run at once are bounded for the server and for each client address, and the refused passwords
/// of an account are bounded (<see cref="SshWindowsPasswordFailures"/>). An admitted login starts one process of the
/// account (<see cref="SshWindowsUserProcess"/>), which ends with the login.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
internal sealed partial class SshWindowsAccountPolicy(
	ISshAccountProvider accounts,
	SshOperatingSystemAccountOptions options,
	ISshHelperProcessLauncher? launcher = null,
	string? serverName = null,
	TimeProvider? time = null,
	ILogger? logger = null) : ISshAccountPolicy
{
	private const string ADMINISTRATORS = "S-1-5-32-544";

	private readonly SshPamHelperSlots _checks = new(options.MaximumPamHelpers, options.MaximumPamHelpersPerSource);
	private readonly TimeProvider _time = time ?? TimeProvider.System;
	private readonly SshWindowsPasswordFailures _failures = new(time ?? TimeProvider.System);

	// The logins of each account that hold a place, by its id.
	private readonly Dictionary<string, int> _logins = new(StringComparer.Ordinal);

	public TimeSpan MinimumRefusalTime => options.MinimumRefusalTime;

	public ISshAccountLogin BeginLogin() => new Login(this);

	/// <summary>Says whether an account is one of the local administrators, as far as its groups tell.</summary>
	/// <param name="account">The account.</param>
	/// <returns><see langword="true"/> for the built-in administrator and every member of the group.</returns>
	internal static bool IsAdministrator(SshAccount account) =>
		account.Id.EndsWith("-500", StringComparison.Ordinal) || account.Groups.Any(static group => group.Id == ADMINISTRATORS);

	/// <summary>Says whether the rule of the administrators lets a login go on.</summary>
	/// <param name="account">The account.</param>
	/// <param name="administrator">Whether it is an administrator.</param>
	/// <param name="methods">The authentication methods that passed.</param>
	/// <returns>
	/// <see langword="true"/> for another account, and for an administrator that the settings name when every method that
	/// passed is a key or Kerberos.
	/// </returns>
	internal bool AllowsLogin(SshAccount account, bool administrator, IReadOnlyList<string> methods) =>
		!administrator
		// Windows compares names without regard to case.
		|| (options.PrivilegedAccounts.Contains(account.Name, StringComparer.OrdinalIgnoreCase)
			&& methods.Count > 0
			&& methods.All(static method => method is "publickey" or "gssapi-with-mic" or "gssapi-keyex"));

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

	/// <summary>One login and the token it holds.</summary>
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	internal sealed class Login(SshWindowsAccountPolicy policy) : ISshAccountLogin
	{
		private const string NO_ACCOUNT = "There is no account of the name.";
		private const string PRIVILEGED = "An administrator logs in only when it is named, by a key or Kerberos.";
		private const string GUESSED = "Too many passwords of the account were refused lately.";

		private readonly SemaphoreSlim _turn = new(1, 1);
		private SshWindowsLogon? _logon;
		private string? _account;
		private string? _counted;
		private bool _started;
		private bool _disposed;

		/// <summary>Gets the token of the admitted account, or <see langword="null"/> before a login is admitted.</summary>
		public SshWindowsLogon? Admitted { get; private set; }

		/// <summary>Gets the process of the account, or <see langword="null"/> before it started.</summary>
		public SshWindowsUserProcess? Process { get; private set; }

		public async ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(attempt);
			SshAccount? account = await policy.FindAsync(attempt.UserName, cancellationToken).ConfigureAwait(false);

			if (account is null)
			{
				return Rejected(NO_ACCOUNT);
			}

			// Before the logon, so that nobody can lock an administrator out by guessing.
			if (IsAdministrator(account))
			{
				return Rejected(PRIVILEGED);
			}

			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				Drop();
				Action leave = await policy._checks.EnterAsync(attempt.RemoteEndPoint, cancellationToken).ConfigureAwait(false);

				if (!policy._failures.TryBegin(account.Id))
				{
					leave();

					return Rejected(GUESSED);
				}

				ReadOnlyMemory<char> password = attempt.Password;
				SshWindowsLogon logon = await RunAsync(
					() =>
					{
						// Counted here, where the check ends, whether or not anybody still waits for it.
						bool accepted = false;

						try
						{
							SshWindowsLogon given = SshWindowsTokens.LogOnWithPassword(account, password.Span);
							accepted = true;

							return given;
						}
						finally
						{
							policy._failures.End(account.Id, accepted);
							leave();
						}
					},
					cancellationToken).ConfigureAwait(false);

				if (logon.IsAdministrator)
				{
					logon.Dispose();

					return Rejected(PRIVILEGED);
				}

				(_logon, _account) = (logon, account.Id);

				return new SshPasswordVerification { Status = SshPasswordStatus.Accepted };
			}
			catch (IOException exception)
			{
				return Rejected(exception.Message);
			}
			finally
			{
				_ = _turn.Release();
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

			if (!policy.AllowsLogin(account, IsAdministrator(account), user.Methods))
			{
				return PRIVILEGED;
			}

			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				Admitted = null;

				string? refusal = await RunAsync(
					() => SshWindowsAccountChecks.FindRefusal(account, policy._time.GetUtcNow()), cancellationToken).ConfigureAwait(false);

				if (refusal is not null)
				{
					Drop();

					return refusal;
				}

				// The token of the password, which reaches the network, when it is this account's.
				if (_logon is null || _account != account.Id)
				{
					Drop();
					(_logon, _account) = (await RunAsync(() => SshWindowsTokens.LogOnWithoutPassword(account), cancellationToken)
						.ConfigureAwait(false), account.Id);
				}

				// The token knows groups that the list of the account does not, those of a domain among them.
				if (!policy.AllowsLogin(account, _logon.IsAdministrator || IsAdministrator(account), user.Methods))
				{
					Drop();

					return PRIVILEGED;
				}

				if (_counted is null)
				{
					if (!policy.TryTake(account.Id))
					{
						return "The account is logged in as often as it may be.";
					}

					_counted = account.Id;
				}

				Admitted = _logon;

				return null;
			}
			catch (IOException exception)
			{
				Drop();

				return exception.Message;
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		public async ValueTask<SshAccountProcess> StartProcessAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(user);
			await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_disposed, this);

				if (_started
					|| Admitted is not { } logon
					|| user.Account is not { } account
					|| account.Id != _account
					|| policy._launcher is not { } starter)
				{
					throw new IOException("There is no admitted session to start a process of.");
				}

				_started = true;

				try
				{
					Process = await SshWindowsUserProcess
						.StartAsync(starter, logon.Token, account.Name, policy._serverName, policy._logger, cancellationToken)
						.ConfigureAwait(false);
				}
				catch (IOException exception) when (policy._logger is { } log)
				{
					NotStarted(log, exception.Message);

					throw;
				}

				return new SshAccountProcess(Process.Channel, Process.Environment);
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
				Admitted = null;

				Task ended = Task.CompletedTask;

				if (Process is { } process)
				{
					Process = null;
					ended = process.Ended;
					await process.DisposeAsync().ConfigureAwait(false);
				}

				Drop();

				if (_counted is { } account)
				{
					_counted = null;
					// Given back when nothing of the login runs, so that the limit counts what still does.
					_ = ended.ContinueWith(
						_ => policy.GiveBack(account),
						CancellationToken.None,
						TaskContinuationOptions.ExecuteSynchronously,
						TaskScheduler.Default);
				}
			}
			finally
			{
				_ = _turn.Release();
			}
		}

		private static SshPasswordVerification Rejected(string reason) =>
			new() { Status = SshPasswordStatus.Rejected, Reason = reason };

		// The calls block, so they run aside; a result nobody waits for any more is disposed of.
		private static async Task<T> RunAsync<T>(Func<T> call, CancellationToken cancellationToken)
		{
			Task<T> running = Task.Run(call, CancellationToken.None);

			try
			{
				return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				_ = running.ContinueWith(
					static task => (task.Result as IDisposable)?.Dispose(),
					CancellationToken.None,
					TaskContinuationOptions.OnlyOnRanToCompletion,
					TaskScheduler.Default);

				throw;
			}
		}

		private void Drop()
		{
			_logon?.Dispose();
			_logon = null;
			_account = null;
		}
	}

	private readonly ISshHelperProcessLauncher? _launcher = launcher;
	private readonly string? _serverName = serverName;
	private readonly ILogger? _logger = logger;

	[LoggerMessage(Level = LogLevel.Error, Message = "No process of an account was started: {Reason}")]
	private static partial void NotStarted(ILogger logger, string reason);

	private ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken) =>
		accounts.FindAsync(userName, cancellationToken);
}
