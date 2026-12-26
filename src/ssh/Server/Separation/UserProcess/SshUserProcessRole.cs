// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>The work of the process of a logged-in account: it runs the registered shell and command handlers.</summary>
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
	public TimeSpan TimeToClose => TimeSpan.FromSeconds(20);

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

		if (!OperatingSystem.IsLinux()
			|| account.Id != Launch.SshSeparationNative.EffectiveUser().ToString(CultureInfo.InvariantCulture))
		{
			throw new IOException("The process is not that of the account.");
		}

		string? name = serverName.Length == 0 ? null : serverName;
		SshServerSetup setup = (SshServerSetup)services.GetService(typeof(SshServerSetup))!;
		ISshCommandHandler? commands = setup.Selected<ISshCommandHandler>(services, name, SshServerHandlerFeatureSeams.COMMAND_HANDLER);
		ISshShellHandler? shell = setup.Selected<ISshShellHandler>(services, name, SshServerHandlerFeatureSeams.SHELL_HANDLER);
		Replace(SshUserEnvironment.Compose(account, login, new Dictionary<string, string>(StringComparer.Ordinal)));
		ConcurrentDictionary<uint, SshUserProgram> programs = new();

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
			await Task.WhenAll(programs.Values.Select(static program => program.EndAsync())).ConfigureAwait(false);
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
