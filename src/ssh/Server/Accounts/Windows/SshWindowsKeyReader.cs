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

/// <summary>The login keys of accounts, each read from the profile folder by a process of the account.</summary>
/// <remarks>
/// <para>
/// Each lookup starts a process under the token of a logon without a password, which reads and parses the files
/// (<see cref="SshWindowsKeyReaderRole"/>); the server parses only its bounded answer. An account without a profile
/// folder has no keys. The files are asked for the name the system gives the account, whatever the client typed, so that
/// every spelling finds the same entries. A refusal is recorded in the audit trail with its reason. Readers are bounded in
/// number, per account too, and in time. Keys are not changed through this store yet.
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

			// An administrator that is not named does not log in, so nothing of it is read.
			if (account is null
				|| (SshWindowsAccountPolicy.IsAdministrator(account)
					&& !options.PrivilegedAccounts.Contains(account.Name, StringComparer.OrdinalIgnoreCase)))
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
	/// <exception cref="NotSupportedException">Always: keys are only read.</exception>
	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of a Windows account are not changed through this server yet.");

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: keys are only read.</exception>
	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of a Windows account are not changed through this server yet.");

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

	// Blocks for the logon. The process is bounded in time of its own, since the places are held until it is gone.
	private async Task<IReadOnlyList<SshAuthorizedKey>> ReadAsync(SshAccount account)
	{
		using SshWindowsLogon logon = SshWindowsTokens.LogOnWithoutPassword(account);

		if (ProfileFolder(logon.Token) is not { } profile)
		{
			return [];
		}

		using CancellationTokenSource bound = new(options.KeyReadTimeout, time);
		ISshHelperProcess reader = await launcher
			.StartAsUserAsync(SshWindowsKeyReaderRole.ROLE, logon.Token, serverName, bound.Token)
			.ConfigureAwait(false);

		try
		{
			await using (reader.ConfigureAwait(false))
			{
				try
				{
					await SshKeyReaderMessages.WriteAsync(reader.Channel, new SshKeyReaderMessages.Request(account.Name, profile), bound.Token)
						.ConfigureAwait(false);
					SshKeyReaderMessages.Reply reply = await SshKeyReaderMessages
						.ReadReplyAsync(reader.Channel, SshKeyReaderMessages.KeyTypes, bound.Token)
						.ConfigureAwait(false);

					return reply.Refusal is null ? reply.Keys : throw new SshKeyException(reply.Refusal) { Failure = reply.Failure };
				}
				catch
				{
					reader.Kill();

					throw;
				}
			}
		}
		finally
		{
			// The places of the reading are held until nothing of the process runs.
			await reader.Exited.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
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
