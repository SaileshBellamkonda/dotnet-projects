// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>
/// The work of the process of a logged-in account: it runs the registered shell and command handlers, carries out its
/// file operations, and connects and listens for its forwarding.
/// </summary>
/// <remarks>
/// <para>
/// The process has taken the account's identity before the role runs, and the role ends at once when its effective user
/// id is not that of the account the server names. Its environment is replaced by that of the account, so that a program
/// a handler starts gets nothing of the server's.
/// </para>
/// <para>Specification: RFC 4254 sections 6.5, 6.7, 6.9 and 6.10.</para>
/// </remarks>
internal sealed class SshUserProcessRole(IServiceProvider services) : ISshHelperProcessRole
{
	public string Name => SshAccountProcess.ROLE;

	// Programs of the session of a user may raise their rights, as sudo does.
	public bool MayGainPrivileges => true;

	// Ending the programs takes what their handler gives them.
	public TimeSpan TimeToClose => TimeSpan.FromSeconds(15);

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "The carrying of file operations is awaited before the link is disposed of.")]
	public async Task RunAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channel);
		using SshUserLink link = new(channel);

		if (await link.ReadAsync(cancellationToken).ConfigureAwait(false) is not (SshUserFrame.Hello, 0, byte[] fields))
		{
			throw SshUserLink.Malformed();
		}

		(string serverName, SshAuthenticatedUser user, Dictionary<string, string> login) = SshUserLink.Parse(fields, ReadHello);
		SshAccount account = user.Account!;

		if ((!RunsAs(account) ? "The process is not that of the account." : ProfileProblem()) is { } problem)
		{
			await link.SendAsync(SshUserFrame.Refused, 0, writer => writer.Write(problem)).ConfigureAwait(false);

			throw new IOException(problem);
		}

		string? name = serverName.Length == 0 ? null : serverName;
		SshServerSetup setup = (SshServerSetup)services.GetService(typeof(SshServerSetup))!;
		ISshCommandHandler? commands = setup.Selected<ISshCommandHandler>(services, name, SshServerHandlerFeatureSeams.COMMAND_HANDLER);
		ISshShellHandler? shell = setup.Selected<ISshShellHandler>(services, name, SshServerHandlerFeatureSeams.SHELL_HANDLER);
		Replace(SshUserEnvironment.Compose(account, login, new Dictionary<string, string>(StringComparer.Ordinal)));
		ConcurrentDictionary<uint, SshUserProgram> programs = new();
		ISshAccountServiceSession? files = services.GetKeyedServices<ISshAccountService>(name)
			.FirstOrDefault(static service => service.UsesAccountProcess)?.OpenForAccount(user);
		// One after the other, beside the loop, so that a slow disk holds up no program.
		Channel<(uint Id, byte[] Data)> operations = Channel.CreateUnbounded<(uint Id, byte[] Data)>();
		Task carrying = CarryFilesAsync(link, files, operations.Reader, cancellationToken);
		SshUserForwarding forwarding = new(services, name, link);
		// Releases the ports of the displays last, after the programs are ended: a program may use DISPLAY until then.
		await using ConfiguredAsyncDisposable released = forwarding.ConfigureAwait(false);

		try
		{
			while (await link.ReadAsync(cancellationToken).ConfigureAwait(false) is { } frame)
			{
				(SshUserFrame kind, uint id, byte[] data) = frame;

				if (kind == SshUserFrame.Start)
				{
					SshUserProgram program = SshUserProgram.Read(link, id, user, login, data);

					if (!programs.TryAdd(id, program))
					{
						throw SshUserLink.Malformed();
					}

					program.Start(commands, shell, cancellationToken);
				}
				else if (kind == SshUserFrame.Files)
				{
					_ = operations.Writer.TryWrite((id, data));
				}
				else if (forwarding.Take(kind, id, data))
				{
					continue;
				}
				else if (programs.TryGetValue(id, out SshUserProgram? program))
				{
					program.Receive(kind, data);

					if (kind == SshUserFrame.Close)
					{
						// Kept until it has ended, so that the end of the process waits for it too.
						_ = program.EndAsync().ContinueWith(
							_ => programs.TryRemove(id, out SshUserProgram? _),
							CancellationToken.None,
							TaskContinuationOptions.ExecuteSynchronously,
							TaskScheduler.Default);
					}
				}
			}
		}
		finally
		{
			// The server is gone or done: nothing of the account is left running.
			await forwarding.StopAsync().ConfigureAwait(false);
			_ = operations.Writer.TryComplete();
			await carrying.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			if (files is not null)
			{
				await files.DisposeAsync().ConfigureAwait(false);
			}

			await Task.WhenAll(programs.Values.Select(static program => program.EndAsync())).ConfigureAwait(false);
		}
	}

	// The id of an account is its user id on Linux and its security identifier on Windows.
	private static bool RunsAs(SshAccount account)
	{
		if (OperatingSystem.IsWindows())
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();

			return identity.User?.Value == account.Id;
		}

		return OperatingSystem.IsLinux()
			&& account.Id == Launch.SshSeparationNative.EffectiveUser().ToString(CultureInfo.InvariantCulture);
	}

	// Windows gives a user whose profile it cannot load a temporary one, which is deleted at the end: nothing of the user
	// would be there and nothing kept, so the session is refused
	// (https://learn.microsoft.com/en-us/windows/win32/api/userenv/nf-userenv-getprofiletype).
	private static string? ProfileProblem()
	{
		if (!OperatingSystem.IsWindows())
		{
			return null;
		}

		if (!Launch.SshWindowsSeparationNative.GetProfileType(out uint flags))
		{
			return string.Create(CultureInfo.InvariantCulture, $"GetProfileType failed with error {Marshal.GetLastPInvokeError()}.");
		}

		return (flags & Launch.SshWindowsSeparationNative.PT_TEMPORARY) != 0
			? "The system loaded a temporary profile in place of that of the account."
			: null;
	}

	private static async Task CarryFilesAsync(
		SshUserLink link,
		ISshAccountServiceSession? files,
		ChannelReader<(uint Id, byte[] Data)> operations,
		CancellationToken cancellationToken)
	{
		await foreach ((uint id, byte[] data) in operations.ReadAllAsync(cancellationToken).ConfigureAwait(false))
		{
			// Without a file service here, which the host's registration decides, an empty reply says so.
			ReadOnlyMemory<byte> result = files is null
				? ReadOnlyMemory<byte>.Empty
				: await files.HandleAsync(data, cancellationToken).ConfigureAwait(false);
			CryptographicOperations.ZeroMemory(data);
			await link.SendDataAsync(SshUserFrame.FilesResult, id, result.Span).ConfigureAwait(false);
		}
	}

	private static (string ServerName, SshAuthenticatedUser User, Dictionary<string, string> Login) ReadHello(BinaryReader reader)
	{
		string serverName = reader.ReadString();
		string accountName = reader.ReadString();
		string id = reader.ReadString();
		string home = reader.ReadString();
		string shell = reader.ReadString();
		SshAccountGroup[] groups = new SshAccountGroup[SshUserLink.Count(reader)];

		for (int i = 0; i < groups.Length; i++)
		{
			string groupId = reader.ReadString();
			groups[i] = new SshAccountGroup(groupId, reader.ReadString());
		}

		string userName = reader.ReadString();
		string[] methods = new string[SshUserLink.Count(reader)];

		for (int i = 0; i < methods.Length; i++)
		{
			methods[i] = reader.ReadString();
		}

		SshAuthenticatedUser user = new()
		{
			UserName = userName,
			Methods = methods,
			Account = new SshAccount { Name = accountName, Id = id, HomeDirectory = home, Shell = shell, Groups = groups },
		};

		return (serverName, user, SshUserLink.ReadVariables(reader));
	}

	// Of this process, which does this one thing: what a handler starts with no environment of its own gets this.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A variable that cannot be set is not there.")]
	private static void Replace(Dictionary<string, string> variables)
	{
		foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
		{
			Environment.SetEnvironmentVariable((string)entry.Key, null);
		}

		foreach ((string name, string value) in variables)
		{
			try
			{
				Environment.SetEnvironmentVariable(name, value);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// Left out.
			}
		}
	}
}
