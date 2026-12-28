// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The process of a logged-in Windows account, with the profile of the account loaded while it runs.</summary>
/// <remarks>
/// <para>
/// The profile is loaded before the process starts, and a profile that cannot be loaded refuses it. Its environment is that
/// which the system gives for the token. Disposing ends the process and everything it started, and then unloads the
/// profile (<see href="https://learn.microsoft.com/en-us/windows/win32/api/userenv/nf-userenv-loaduserprofilew">LoadUserProfile</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/userenv/nf-userenv-createenvironmentblock">CreateEnvironmentBlock</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed partial class SshWindowsUserProcess : IAsyncDisposable
{
	private readonly ISshHelperProcess _process;
	private readonly Profile _profile;
	private readonly ILogger? _logger;
	private readonly Task _ended;

	private SshWindowsUserProcess(ISshHelperProcess process, Profile profile, ILogger? logger)
	{
		_process = process;
		_profile = profile;
		_logger = logger;
		_ended = UnloadAfterAsync();
	}

	/// <summary>Gets the channel to the process.</summary>
	public Stream Channel => _process.Channel;

	/// <summary>Gets the variables of the account.</summary>
	public IReadOnlyDictionary<string, string> Environment => _profile.Environment;

	/// <summary>Gets the identifier of the process.</summary>
	public int ProcessId => _process.ProcessId;

	/// <summary>Gets a task that completes when nothing of the process runs and the profile was unloaded.</summary>
	public Task Ended => _ended;

	/// <summary>Loads the profile of an account and starts its process.</summary>
	/// <param name="launcher">What starts the process.</param>
	/// <param name="token">A primary token of the account.</param>
	/// <param name="accountName">The name of the account.</param>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="logger">Takes the failures of ending, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the process.</returns>
	/// <exception cref="IOException">Thrown when a step fails; the message names the call and its error.</exception>
	public static async Task<SshWindowsUserProcess> StartAsync(
		ISshHelperProcessLauncher launcher,
		SafeAccessTokenHandle token,
		string accountName,
		string? serverName,
		ILogger? logger,
		CancellationToken cancellationToken = default)
	{
		// Loading blocks; a profile nobody waits for any more is unloaded.
		Task<Profile> loading = Task.Run(() => Profile.Load(token, accountName), CancellationToken.None);
		Profile profile;

		try
		{
			profile = await loading.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = loading.ContinueWith(
				static loaded => loaded.Result.Unload(),
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnRanToCompletion,
				TaskScheduler.Default);

			throw;
		}

		try
		{
			ISshHelperProcess process = await launcher
				.StartAsUserAsync(SshAccountProcess.ROLE, profile.Token, serverName, cancellationToken)
				.ConfigureAwait(false);

			return new SshWindowsUserProcess(process, profile, logger);
		}
		catch
		{
			Report(logger, profile.Unload());

			throw;
		}
	}

	/// <summary>Ends the process and waits a bounded time for its end; <see cref="Ended"/> says when it has come.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public async ValueTask DisposeAsync()
	{
		try
		{
			await _process.DisposeAsync().ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			NotEnded(_logger, exception.Message);
		}

		if (_process.Exited.IsCompleted)
		{
			await _ended.ConfigureAwait(false);
		}
		else
		{
			NotEnded(_logger, "Processes of the login still run.");
		}
	}

	// The profile is unloaded once nothing of the job runs, however long that takes.
	private async Task UnloadAfterAsync()
	{
		await _process.Exited.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (_process.Exited.Exception?.InnerException is { } failure)
		{
			// The job ended what it held with its last handle.
			NotEnded(_logger, failure.Message);
		}

		Report(_logger, _profile.Unload());
	}

	private static void Report(ILogger? logger, string? failure)
	{
		if (failure is not null)
		{
			NotEnded(logger, failure);
		}
	}

	private static void NotEnded(ILogger? logger, string reason)
	{
		if (logger is not null)
		{
			EndFailed(logger, reason);
		}
	}

	[LoggerMessage(Level = LogLevel.Error, Message = "The process of an account could not be ended or its profile unloaded: {Reason}")]
	private static partial void EndFailed(ILogger logger, string reason);

	/// <summary>A loaded profile and the token it was loaded for.</summary>
	private sealed class Profile
	{
		private readonly nint _handle;
		private bool _unloaded;

		private Profile(SafeAccessTokenHandle token, nint handle, Dictionary<string, string> environment)
		{
			Token = token;
			_handle = handle;
			Environment = environment;
		}

		public SafeAccessTokenHandle Token { get; }

		public IReadOnlyDictionary<string, string> Environment { get; }

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The profile owns the token; a failed step disposes it.")]
		public static Profile Load(SafeAccessTokenHandle token, string accountName)
		{
			// The system asks for both of whoever loads a profile.
			SshWindowsTokens.EnablePrivilege("SeBackupPrivilege");
			SshWindowsTokens.EnablePrivilege("SeRestorePrivilege");

			// Kept apart, so that the profile can be unloaded whatever became of the login's token.
			if (!DuplicateToken(token, TOKEN_ALL_ACCESS, 0, SECURITY_IMPERSONATION, TOKEN_PRIMARY, out SafeAccessTokenHandle own))
			{
				int error = Marshal.GetLastPInvokeError();
				own.Dispose();

				throw Failed("DuplicateTokenEx", error);
			}

			nint name = Marshal.StringToHGlobalUni(accountName[(accountName.IndexOf('\\', StringComparison.Ordinal) + 1)..]);

			try
			{
				ProfileInformation information = new()
				{
					Size = (uint)Marshal.SizeOf<ProfileInformation>(),
					Flags = PI_NOUI,
					UserName = name,
				};

				if (!LoadUserProfile(own, ref information))
				{
					throw Failed("LoadUserProfileW", Marshal.GetLastPInvokeError());
				}

				try
				{
					return new Profile(own, information.Profile, ReadEnvironment(own));
				}
				catch
				{
					_ = UnloadUserProfile(own, information.Profile);

					throw;
				}
			}
			catch
			{
				own.Dispose();

				throw;
			}
			finally
			{
				Marshal.FreeHGlobal(name);
			}
		}

		/// <summary>Unloads the profile and closes the token.</summary>
		/// <returns>The failure, or <see langword="null"/>.</returns>
		public string? Unload()
		{
			if (_unloaded)
			{
				return null;
			}

			_unloaded = true;

			using (Token)
			{
				return UnloadUserProfile(Token, _handle) ? null : Describe("UnloadUserProfile", Marshal.GetLastPInvokeError());
			}
		}

		// Name, equals sign and value, each ended by a zero, then one more.
		private static Dictionary<string, string> ReadEnvironment(SafeAccessTokenHandle token)
		{
			if (!CreateEnvironmentBlock(out nint block, token, inherit: false))
			{
				throw Failed("CreateEnvironmentBlock", Marshal.GetLastPInvokeError());
			}

			try
			{
				Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase);

				for (nint at = block; Marshal.PtrToStringUni(at) is { Length: > 0 } entry; at += (entry.Length + 1) * sizeof(char))
				{
					// A name that starts with the sign is one of the command processor, of no use to a new process.
					int sign = entry.IndexOf('=', StringComparison.Ordinal);

					if (sign > 0)
					{
						variables[entry[..sign]] = entry[(sign + 1)..];
					}
				}

				return variables;
			}
			finally
			{
				_ = DestroyEnvironmentBlock(block);
			}
		}
	}
}
