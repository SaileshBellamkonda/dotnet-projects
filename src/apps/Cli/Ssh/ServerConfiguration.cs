// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The configuration of <c>serve</c>; <see cref="SshApplication"/> shows its form.</summary>
internal sealed record ServerConfiguration
{
	/// <summary>Gets the addresses to listen on; none for the loopback addresses.</summary>
	public IReadOnlyList<string> Listen { get; set; } = [];

	/// <summary>Gets the port; 0 takes a free one.</summary>
	public int Port { get; set; } = 2222;

	/// <summary>Gets the private key files of the server.</summary>
	public IReadOnlyList<string> HostKeys { get; set; } = [];

	/// <summary>Gets a value that indicates whether the legacy algorithms are offered.</summary>
	public bool LegacyAlgorithms { get; set; }

	/// <summary>Gets a value that indicates whether a privileged server may run programs for its users.</summary>
	public bool AllowPrivilegedShell { get; set; }

	/// <summary>Gets what the users are: left out for those of this file, or <c>operatingSystem</c> for accounts.</summary>
	public string? Accounts { get; set; }

	/// <summary>Gets whether the users are accounts of the operating system.</summary>
	[JsonIgnore]
	public bool UsesAccounts => Accounts is not null;

	/// <summary>Gets the users who can log in; with accounts, the rules by account or group.</summary>
	public IReadOnlyList<ServerUser> Users { get; set; } = [];

	/// <summary>Gets the addresses to bind.</summary>
	[JsonIgnore]
	public IReadOnlyList<IPAddress> Addresses => Listen.Count > 0
		? [.. Listen.Select(IPAddress.Parse)]
		: Socket.OSSupportsIPv6 ? [IPAddress.Loopback, IPAddress.IPv6Loopback] : [IPAddress.Loopback];

	/// <summary>Gets the settings that weaken the server, each as a sentence that names it.</summary>
	[JsonIgnore]
	public IEnumerable<string> WeakSettings
	{
		get
		{
			if (LegacyAlgorithms)
			{
				yield return "legacyAlgorithms offers algorithms that are broken or weak.";
			}

			foreach (ServerUser user in Users.Where(static user => user.NoAuthentication))
			{
				yield return $"noAuthentication lets anyone log in as '{user.Name}'.";
			}
		}
	}

	/// <summary>Gets why a server with this configuration must not start as the account it runs as.</summary>
	/// <param name="privileged">Whether that account is root or elevated.</param>
	/// <returns>The problem, or <see langword="null"/>.</returns>
	public string? PrivilegeProblem(bool privileged) =>
		privileged && !UsesAccounts && !AllowPrivilegedShell && Users.Any(static user => user.Shell || user.Exec)
			? "shell and exec run programs as the account of the server, which is root or elevated here. Run the server as another account, or set allowPrivilegedShell."
			: null;

	/// <summary>Reads a configuration file and makes every path in it full.</summary>
	/// <param name="path">The file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the configuration.</returns>
	/// <exception cref="InvalidDataException">Thrown when the file cannot be read or does not hold a configuration.</exception>
	public static async Task<ServerConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
	{
		string full = Path.GetFullPath(path);
		ServerConfiguration? read;

		try
		{
			FileStream file = File.OpenRead(full);

			await using (file.ConfigureAwait(false))
			{
				LocalFiles.RefuseWritableByOthers(file);
				read = await JsonSerializer.DeserializeAsync(file, ServerJsonContext.Default.ServerConfiguration, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
		{
			throw new InvalidDataException($"{full}: {exception.Message}", exception);
		}

		if (read is null)
		{
			throw new InvalidDataException($"{full}: there is no configuration in it.");
		}

		ServerConfiguration checkedConfiguration = read.Checked(Path.GetDirectoryName(full)!);

		try
		{
			checkedConfiguration.KeepApartFromSftp(full);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new InvalidDataException($"{full}: {exception.Message}", exception);
		}

		return checkedConfiguration;
	}

	// A user who reaches one of these over SFTP can take the identity of the server, or let in whom they like.
	private void KeepApartFromSftp(string configuration)
	{
		string[] files = [configuration, .. HostKeys, .. Users.Select(static user => user.AuthorizedKeys).OfType<string>()];

		foreach (ServerUser user in Users)
		{
			if (user.SftpRoot is { } root && files.FirstOrDefault(file => LocalFiles.IsBelow(file, root)) is { } held)
			{
				throw Invalid($"The sftpRoot of '{user.Name}' holds {held}, which the server relies on. Give it a folder of its own.");
			}
		}
	}

	private static InvalidDataException Invalid(string problem) => new(problem);

	private ServerConfiguration Checked(string folder)
	{
		if (Listen.Any(static address => !IPAddress.TryParse(address, out _)))
		{
			throw Invalid("listen holds something that is not an IP address.");
		}

		if (Port is < 0 or > IPEndPoint.MaxPort)
		{
			throw Invalid("port is not from 0 to 65535.");
		}

		if (HostKeys.Count == 0 || HostKeys.Any(string.IsNullOrWhiteSpace))
		{
			throw Invalid("hostKeys has to name one or more private key files.");
		}

		if (UsesAccounts)
		{
			CheckAccountRules();
		}
		else
		{
			CheckUsers();
		}

		return this with
		{
			HostKeys = [.. HostKeys.Select(key => Path.GetFullPath(key, folder))],
			Users = UsesAccounts ? Users : [.. Users.Select(user => Checked(user, folder))],
		};
	}

	private void CheckUsers()
	{
		if (Users.FirstOrDefault(static user => user?.Group is not null || user?.Sftp == true) is { } other)
		{
			throw Invalid($"The user '{other.Group ?? other.Name}' has group or sftp, which need accounts.");
		}

		if (Users.Any(static user => user is null || string.IsNullOrWhiteSpace(user.Name)))
		{
			throw Invalid("users holds an entry without a name.");
		}

		if (Users.DistinctBy(static user => user.Name, StringComparer.Ordinal).Count() != Users.Count)
		{
			throw Invalid("users holds a name twice.");
		}
	}

	// What would weaken the separation of accounts, or what the accounts themselves already say, is refused and not
	// merely ignored.
	private void CheckAccountRules()
	{
		if (Accounts != "operatingSystem")
		{
			throw Invalid("accounts is left out or is operatingSystem.");
		}

		if (!OperatingSystem.IsLinux())
		{
			throw Invalid("accounts needs Linux.");
		}

		if (AllowPrivilegedShell)
		{
			throw Invalid("allowPrivilegedShell does not apply to accounts: each program runs as the account that logged in.");
		}

		if (LegacyAlgorithms)
		{
			throw Invalid("legacyAlgorithms cannot be used with accounts.");
		}

		if (Users.Any(static user => user is null || string.IsNullOrWhiteSpace(user.Name) == string.IsNullOrWhiteSpace(user.Group)))
		{
			throw Invalid("Each entry of users names an account (name) or a group (group), and not both.");
		}

		if (Users.DistinctBy(static user => (user.Name, user.Group)).Count() != Users.Count)
		{
			throw Invalid("users holds a rule twice.");
		}

		foreach (ServerUser user in Users)
		{
			string rule = user.Group ?? user.Name;

			if (user.NoAuthentication)
			{
				throw Invalid($"noAuthentication of '{rule}' cannot be used with accounts.");
			}

			if (user.AuthorizedKeys is not null)
			{
				throw Invalid($"authorizedKeys of '{rule}' cannot be used with accounts: keys are read from the home folder.");
			}

			if (user.SftpRoot is not null)
			{
				throw Invalid($"sftpRoot of '{rule}' cannot be used with accounts: set sftp, which starts in the home folder.");
			}
		}
	}

	private static ServerUser Checked(ServerUser user, string folder)
	{
		string? keys = user.AuthorizedKeys is { Length: > 0 } named ? Path.GetFullPath(named, folder) : null;
		string? root = user.SftpRoot is { Length: > 0 } folderName ? Path.GetFullPath(folderName, folder) : null;

		if (keys is null && !user.NoAuthentication)
		{
			throw Invalid($"The user '{user.Name}' has no authorizedKeys, so cannot log in.");
		}

		if (keys is not null && !File.Exists(keys))
		{
			throw Invalid($"There is no authorizedKeys file {keys}.");
		}

		return root is not null && !Directory.Exists(root)
			? throw Invalid($"There is no sftpRoot folder {root}.")
			: user with { AuthorizedKeys = keys, SftpRoot = root };
	}
}

/// <summary>A user of the server, who is allowed nothing that is not set here.</summary>
internal sealed record ServerUser
{
	/// <summary>Gets the name the user logs in with.</summary>
	public string Name { get; set; } = string.Empty;

	/// <summary>Gets the group whose accounts a rule is for, in place of a name; with accounts only.</summary>
	public string? Group { get; set; }

	/// <summary>Gets a value that indicates whether SFTP is served, to all the account may reach; with accounts only.</summary>
	public bool Sftp { get; set; }

	/// <summary>Gets the authorized keys store of the user.</summary>
	public string? AuthorizedKeys { get; set; }

	/// <summary>Gets a value that indicates whether the user logs in without proof.</summary>
	public bool NoAuthentication { get; set; }

	/// <summary>Gets the folder SFTP is confined to; none for no SFTP.</summary>
	public string? SftpRoot { get; set; }

	/// <summary>Gets a value that indicates whether the user can start a shell.</summary>
	public bool Shell { get; set; }

	/// <summary>Gets a value that indicates whether the user can run a command.</summary>
	public bool Exec { get; set; }

	/// <summary>Gets a value that indicates whether the user can forward TCP connections.</summary>
	public bool Forwarding { get; set; }
}

/// <summary>The serializer of the configuration, made at build time so that it survives trimming.</summary>
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
	ReadCommentHandling = JsonCommentHandling.Skip,
	AllowDuplicateProperties = false,
	RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ServerConfiguration))]
internal sealed partial class ServerJsonContext : JsonSerializerContext;
