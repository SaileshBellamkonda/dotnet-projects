// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The work of a PAM helper process, which runs as root for one connection.</summary>
/// <remarks>
/// <para>
/// It checks passwords, for an account that may log in, checks the account before a login and opens its session, which
/// it closes when the channel ends, also because the server died. All calls of the library are made on one thread, which is its own: modules tie attributes to the thread
/// that calls them. It refuses when <c>/etc/pam.d</c> has no file of the service, since the library would then take the
/// service <c>other</c> (pam.conf(5)). The user the modules end with has to be the account that was resolved, by user
/// id. It is not dumpable (prctl(2)), so that no core file holds a password.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed partial class SshLinuxPamHelper(ISshHelperProcessLauncher launcher) : ISshHelperProcessRole
{
	public const string ROLE = "pam";

	// pam.conf(5).
	private const string SERVICE_FOLDER = "/etc/pam.d";

	// linux/prctl.h.
	private const int PR_SET_DUMPABLE = 4;

	public string Name => ROLE;

	// What the modules of a session may take to close it.
	public static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(30);

	// From the end of its channel: first the process of the account is ended, then the session is closed.
	public static readonly TimeSpan LongestRun = SshLinuxUserProcess.LongestEnd + CloseTime;

	public TimeSpan TimeToClose => LongestRun;

	// Programs of the session of a user may raise their rights, as sudo does.
	public bool MayGainPrivileges => true;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What the thread fails with is handed to the caller.")]
	public Task RunAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		if (ProcessControl(PR_SET_DUMPABLE, 0, 0, 0, 0) != 0)
		{
			throw new IOException("The PAM helper cannot keep its memory to itself.");
		}

		TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Thread thread = new(() =>
		{
			try
			{
				Serve(channel);
				done.SetResult();
			}
			catch (Exception exception)
			{
				done.SetException(exception);
			}
		})
		{
			Name = "SSH PAM",
		};
		thread.Start();

		return done.Task.WaitAsync(cancellationToken);
	}

	private void Serve(Stream channel)
	{
		SshLinuxPamSession? session = null;

		try
		{
			while (true)
			{
				byte[] buffer = [];

				try
				{
					if (SshPamMessages.ReadRequest(channel, out buffer) is not { } request)
					{
						return;
					}

					if (request.Kind != SshPamMessages.Kind.Run)
					{
						SshPamMessages.WriteReply(channel, Handle(request, ref session));

						continue;
					}

					// The rest of the channel belongs to the process of the account, whose end ends this one. The session
					// is closed on this thread afterwards.
					Run(channel, request, session);

					return;
				}
				finally
				{
					CryptographicOperations.ZeroMemory(buffer);
				}
			}
		}
		finally
		{
			session?.Dispose();
		}
	}

	// Only the account this helper admitted and opened the session of gets a process, with the identity this helper took
	// for it: nothing the server says chooses it.
	private void Run(Stream channel, SshPamMessages.Request request, SshLinuxPamSession? session)
	{
		if (session is not { Opened: true } || session.UserName != request.UserName || session.UserId != request.UserId)
		{
			SshPamMessages.WriteReply(channel, new(SshPamMessages.Outcome.OtherUser, 0));

			return;
		}

		SshLinuxUserProcess.Run(launcher, channel, session);
	}

	private static SshPamMessages.Reply Handle(SshPamMessages.Request request, ref SshLinuxPamSession? session)
	{
		string service = request.Service;

		if (service is "" or "." or ".." || Path.GetFileName(service) != service || !File.Exists(Path.Combine(SERVICE_FOLDER, service)))
		{
			return new(SshPamMessages.Outcome.NoService, 0);
		}

		// A handle is about one user; one that did not get through is not used again.
		if (session is not null && session.UserName != request.UserName)
		{
			session.Dispose();
			session = null;
		}

		session ??= SshLinuxPamSession.Start(service, request.UserName, request.RemoteHost);
		SshPamMessages.Reply reply = request.Kind == SshPamMessages.Kind.Authenticate
			? Authenticate(session, request)
			: Admit(session, request.UserId);

		if (reply.Outcome != SshPamMessages.Outcome.Allowed)
		{
			session.Dispose();
			session = null;
		}

		return reply;
	}

	private static SshPamMessages.Reply Authenticate(SshLinuxPamSession session, SshPamMessages.Request request)
	{
		int result = session.Authenticate(request.Password.Span);

		if (result != 0)
		{
			return Refused(result);
		}

		SshPamMessages.Reply same = SameUser(session, request.UserId);

		if (same.Outcome != SshPamMessages.Outcome.Allowed)
		{
			return same;
		}

		// An account that would be refused later is refused now, so that no partial success says the password is right.
		result = session.CheckAccount();

		return result != 0 ? new(SshPamMessages.Outcome.AccountRefused, result) : same;
	}

	private static SshPamMessages.Reply Admit(SshLinuxPamSession session, string userId)
	{
		if (session.Opened)
		{
			return SameUser(session, userId);
		}

		int result = session.CheckAccount();

		if (result != 0)
		{
			return Refused(result);
		}

		SshPamMessages.Reply same = SameUser(session, userId);

		if (same.Outcome != SshPamMessages.Outcome.Allowed)
		{
			return same;
		}

		// The groups are those of the account now.
		if (SshLinuxAccountProvider.Find(session.UserName) is not { } account || account.Id != userId)
		{
			return new(SshPamMessages.Outcome.OtherUser, 0);
		}

		result = session.Open(
			uint.Parse(account.Groups[0].Id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture),
			account.Id);

		return result != 0 ? Refused(result) : new(SshPamMessages.Outcome.Allowed, 0);
	}

	private static SshPamMessages.Reply Refused(int result) => new(SshPamMessages.Outcome.Refused, result);

	// A module may have changed PAM_USER (pam_get_item(3)).
	private static SshPamMessages.Reply SameUser(SshLinuxPamSession session, string userId) =>
		session.CurrentUser() is { } name && SshLinuxAccountProvider.IsAccountName(name) && SshLinuxAccountProvider.Find(name)?.Id == userId
			? new(SshPamMessages.Outcome.Allowed, 0)
			: new(SshPamMessages.Outcome.OtherUser, 0);

	[LibraryImport("libc", EntryPoint = "prctl")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int ProcessControl(int option, nuint first, nuint second, nuint third, nuint fourth);
}
