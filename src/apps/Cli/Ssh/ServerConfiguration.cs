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

	/// <summary>Gets the users who can log in.</summary>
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
				read = await JsonSerializer.DeserializeAsync(file, ServerJsonContext.Default.ServerConfiguration, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
		{
			throw new InvalidDataException($"{full}: {exception.Message}", exception);
		}

		return read?.Checked(Path.GetDirectoryName(full)!) ?? throw new InvalidDataException($"{full}: there is no configuration in it.");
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

		if (Users.Any(static user => user is null || string.IsNullOrWhiteSpace(user.Name)))
		{
			throw Invalid("users holds an entry without a name.");
		}

		if (Users.DistinctBy(static user => user.Name, StringComparer.Ordinal).Count() != Users.Count)
		{
			throw Invalid("users holds a name twice.");
		}

		return this with
		{
			HostKeys = [.. HostKeys.Select(key => Path.GetFullPath(key, folder))],
			Users = [.. Users.Select(user => Checked(user, folder))],
		};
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
