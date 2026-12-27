// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Accounts.Linux;

using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The login keys of accounts, each read and changed in the profile folder by a process of the account.</summary>
/// <remarks>
/// <para>
/// Each lookup starts a process under the token of a logon without a password, which reads and parses the files
/// (<see cref="SshWindowsKeyReaderRole"/>); the server parses only its bounded answer. An account without a profile
/// folder has no keys and takes none. The files are asked for the name the system gives the account, whatever the client
/// typed, so that every spelling finds the same entries. A refusal is recorded in the audit trail with its reason.
/// Processes are bounded in number, per account too, and in time.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsKeyReader(
	ISshAccountProvider accounts,
	SshOperatingSystemAccountOptions options,
	ISshHelperProcessLauncher launcher,
	string? serverName,
	ISshAuditRecorder? audit,
	TimeProvider time,
	Func<SshAccount, Task<IReadOnlyList<SshAuthorizedKey>>>? read = null) : ISshAuthorizedKeyStore, IDisposable
{
	private const string REASON = "reason";

	private readonly SemaphoreSlim _readers = new(Math.Max(1, options.MaximumKeyReaders));
	private readonly SshKeyReaderSlots _perAccount = new(options.MaximumKeyReadersPerAccount);

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a file is refused or the keys cannot be read in time.</exception>
	public async ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		using CancellationTokenSource late = new(options.KeyReadTimeout, time);
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);

		try
		{
			SshAccount? account = await accounts.FindAsync(userName, bound.Token).ConfigureAwait(false);

			if (account is null || !MayLogIn(account))
			{
				return [];
			}

			// The account first, so that one whose reads do not end cannot take the places of the others.
			Action leave = await _perAccount.EnterAsync(account.Id, bound.Token).ConfigureAwait(false);

			try
			{
				await _readers.WaitAsync(bound.Token).ConfigureAwait(false);
			}
			catch
			{
				leave();

				throw;
			}

			// The places are held until the reading ends, whether or not anybody still waits for it.
			Task<IReadOnlyList<SshAuthorizedKey>> reading = Task.Run(
				async () =>
				{
					try
					{
						return await (read is null ? ReadAsync(account) : read(account)).ConfigureAwait(false);
					}
					finally
					{
						_ = _readers.Release();
						leave();
					}
				},
				CancellationToken.None);

			return await reading.WaitAsync(bound.Token).ConfigureAwait(false);
		}
		catch (SshKeyException exception)
		{
			await RecordAsync(userName, exception.Message, cancellationToken).ConfigureAwait(false);

			throw;
		}
		catch (Exception exception) when (
			exception is IOException or UnauthorizedAccessException or ArgumentException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			string reason = late.IsCancellationRequested ? "The work on the login keys took too long."
				: $"The login keys could not be read: {exception.Message}";
			await RecordAsync(userName, reason, cancellationToken).ConfigureAwait(false);

			throw new SshKeyException(reason, exception);
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when there is no such account, a file is refused or it cannot be written.</exception>
	public async ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(key);
		_ = await ChangeAsync(userName, SshKeyReaderMessages.Operation.Add, key, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when there is no such account, a file is refused or it cannot be written.</exception>
	public async ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(publicKey);

		return await ChangeAsync(userName, SshKeyReaderMessages.Operation.Remove, new SshAuthorizedKey { Key = publicKey }, cancellationToken)
			.ConfigureAwait(false);
	}

	// Gives whether a removal found the key. A process that is waited for no more is ended, which leaves the old file
	// unless it was replaced already.
	private async ValueTask<bool> ChangeAsync(
		string userName,
		SshKeyReaderMessages.Operation act,
		SshAuthorizedKey key,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource late = new(options.KeyReadTimeout, time);
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);

		try
		{
			SshAccount account = await accounts.FindAsync(userName, bound.Token).ConfigureAwait(false) is { } found && MayLogIn(found)
				? found
				: throw new SshKeyException("There is no account whose keys could be changed.");
			Action leave = await _perAccount.EnterAsync(account.Id, bound.Token).ConfigureAwait(false);

			try
			{
				await _readers.WaitAsync(bound.Token).ConfigureAwait(false);

				try
				{
					SshKeyReaderMessages.Reply reply = await RunAsync(account, act, key, bound.Token).ConfigureAwait(false)
						?? (act == SshKeyReaderMessages.Operation.Add
							? throw new SshKeyException("The account has no profile folder.")
							: new SshKeyReaderMessages.Reply([], Refusal: null, SshKeyFailure.Unspecified));

					return reply.Refusal is null ? reply.Removed : throw new SshKeyException(reply.Refusal) { Failure = reply.Failure };
				}
				finally
				{
					_ = _readers.Release();
				}
			}
			finally
			{
				leave();
			}
		}
		catch (SshKeyException exception)
		{
			await RecordAsync(userName, exception.Message, cancellationToken).ConfigureAwait(false);

			throw;
		}
		catch (Exception exception) when (
			exception is IOException or UnauthorizedAccessException or ArgumentException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			string reason = late.IsCancellationRequested ? "The work on the login keys took too long."
				: $"The login keys could not be changed: {exception.Message}";
			await RecordAsync(userName, reason, cancellationToken).ConfigureAwait(false);

			throw new SshKeyException(reason, exception);
		}
	}

	// An administrator that is not named does not log in, so nothing of it is read or changed.
	private bool MayLogIn(SshAccount account) =>
		!SshWindowsAccountPolicy.IsAdministrator(account) || options.PrivilegedAccounts.Contains(account.Name, StringComparer.OrdinalIgnoreCase);

	public void Dispose() => _readers.Dispose();

	/// <summary>Gets the profile folder of the account a token is of.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>The folder, or <see langword="null"/> for an account that has none.</returns>
	/// <exception cref="IOException">Thrown when the system cannot say.</exception>
	internal static string? ProfileFolder(SafeAccessTokenHandle token)
	{
		// The call answers a buffer that is too small with the size it needs (GetUserProfileDirectory).
		const int LONGEST = 32768;
		int length = 0;

		while (true)
		{
			char[] directory = new char[Math.Max(length, 1)];
			int size = length == 0 ? 0 : directory.Length;

			if (GetUserProfileDirectory(token, ref directory[0], ref size))
			{
				return new string(directory, 0, Math.Max(0, Array.IndexOf(directory, '\0')));
			}

			int error = Marshal.GetLastPInvokeError();

			if (error == ERROR_FILE_NOT_FOUND)
			{
				return null;
			}

			if (error != ERROR_INSUFFICIENT_BUFFER || directory.Length >= LONGEST)
			{
				throw new IOException(
					$"{Describe("GetUserProfileDirectory", error)} (buffer {directory.Length}, needed {size}).", error);
			}

			// The size it names, and more than before even where that is not larger.
			length = Math.Min(LONGEST, Math.Max(size, Math.Max(260, directory.Length * 2)));
		}
	}

	private async Task<IReadOnlyList<SshAuthorizedKey>> ReadAsync(SshAccount account)
	{
		using CancellationTokenSource bound = new(options.KeyReadTimeout, time);
		SshKeyReaderMessages.Reply? reply = await RunAsync(account, SshKeyReaderMessages.Operation.Find, key: null, bound.Token)
			.ConfigureAwait(false);

		return reply is null ? []
			: reply.Refusal is null ? reply.Keys
			: throw new SshKeyException(reply.Refusal) { Failure = reply.Failure };
	}

	// Has a process of the account do one thing with its keys; null for an account without a profile folder. Blocks for
	// the logon, and returns once nothing of the process runs, so that the places are held until then.
	private async Task<SshKeyReaderMessages.Reply?> RunAsync(
		SshAccount account,
		SshKeyReaderMessages.Operation act,
		SshAuthorizedKey? key,
		CancellationToken cancellationToken)
	{
		using SshWindowsLogon logon = SshWindowsTokens.LogOnWithoutPassword(account);

		if (ProfileFolder(logon.Token) is not { } profile)
		{
			return null;
		}

		ISshHelperProcess process = await launcher
			.StartAsUserAsync(SshWindowsKeyReaderRole.ROLE, logon.Token, serverName, cancellationToken)
			.ConfigureAwait(false);

		try
		{
			await using (process.ConfigureAwait(false))
			{
				try
				{
					SshKeyReaderMessages.Request request = new(account.Name, profile, act, key);
					await SshKeyReaderMessages.WriteAsync(process.Channel, request, cancellationToken).ConfigureAwait(false);

					return await SshKeyReaderMessages
						.ReadReplyAsync(process.Channel, SshKeyReaderMessages.KeyTypes, cancellationToken)
						.ConfigureAwait(false);
				}
				catch
				{
					process.Kill();

					throw;
				}
			}
		}
		finally
		{
			await process.Exited.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	private async ValueTask RecordAsync(string userName, string reason, CancellationToken cancellationToken)
	{
		if (audit is null)
		{
			return;
		}

		// The login is refused whatever the recorder answers.
		_ = await audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.AUTHORIZED_KEY,
				Time = time.GetUtcNow(),
				Outcome = SshAuditOutcome.Failure,
				UserName = userName,
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { [REASON] = reason },
			},
			cancellationToken).ConfigureAwait(false);
	}
}
