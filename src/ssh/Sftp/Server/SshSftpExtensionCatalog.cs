// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The extensions that the servers of a service collection have, built in and added.</summary>
/// <remarks>
/// <para>
/// It is filled while the services are registered and only read afterwards.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 8; draft-ietf-secsh-filexfer-13 section 4.3.
/// </para>
/// </remarks>
internal sealed class SshSftpExtensionCatalog
{
	// The message numbers a consumer's extension may use for packets of its own.
	private const byte FIRST_OWN_TYPE = 210;

	private readonly List<Entry> _entries = [];
	private readonly HashSet<string?> _withStandard = new(StringComparer.Ordinal);

	/// <summary>Gets the catalog of a service collection, which is made the first time.</summary>
	public static SshSftpExtensionCatalog For(IServiceCollection services)
	{
		if (services.FirstOrDefault(static service => !service.IsKeyedService && service.ServiceType == typeof(SshSftpExtensionCatalog))
			?.ImplementationInstance is SshSftpExtensionCatalog existing)
		{
			return existing;
		}

		SshSftpExtensionCatalog added = new();
		_ = services.AddSingleton(added);

		return added;
	}

	/// <summary>Gets a value that is <see langword="true"/> the first time it is asked for a server.</summary>
	public bool TakesStandard(string? builderName) => _withStandard.Add(builderName);

	/// <summary>Adds an extension of a server.</summary>
	/// <param name="builderName">The server.</param>
	/// <param name="name">The name it is asked for under.</param>
	/// <param name="handler">The extension, when it is there already.</param>
	/// <param name="serviceKey">The key of the service that makes it, when a factory does.</param>
	public void Add(string? builderName, string name, ISshSftpExtensionHandler? handler = null, object? serviceKey = null) =>
		_entries.Add(new Entry(builderName, name, handler, serviceKey));

	public void Remove(string? builderName, string name) =>
		_ = _entries.RemoveAll(entry => entry.BuilderName == builderName && entry.Name == name);

	/// <summary>
	/// Gets a value that says whether every extension of a server announces the name it was added under and has packet
	/// types that are its own.
	/// </summary>
	public bool IsSound(IServiceProvider services, string? builderName)
	{
		HashSet<byte> taken = [];

		return _entries.Where(entry => entry.BuilderName == builderName).All(entry =>
			Made(services, entry) is not { } handler
			|| (handler.Announcement.Name == entry.Name && handler.PacketTypes.All(type => type >= FIRST_OWN_TYPE && taken.Add(type))));
	}

	/// <summary>Gets what one session of a server serves.</summary>
	/// <param name="services">The services.</param>
	/// <param name="builderName">The server.</param>
	/// <param name="disabled">The built-in extensions that are switched off.</param>
	public SshSftpServerExtensions Resolve(IServiceProvider services, string? builderName, IReadOnlySet<string> disabled)
	{
		HashSet<string> builtIn = new(StringComparer.Ordinal);
		List<(string Name, ISshSftpExtensionHandler Handler)> added = [];

		foreach (Entry entry in _entries.Where(entry => entry.BuilderName == builderName))
		{
			if (Made(services, entry) is { } handler)
			{
				added.Add((entry.Name, handler));
			}
			else if (!disabled.Contains(entry.Name))
			{
				_ = builtIn.Add(entry.Name);
			}
		}

		return new SshSftpServerExtensions(builtIn, added);
	}

	private static ISshSftpExtensionHandler? Made(IServiceProvider services, Entry entry) =>
		entry.Handler ?? (entry.ServiceKey is { } key ? services.GetRequiredKeyedService<ISshSftpExtensionHandler>(key) : null);

	// Neither a handler nor a key stands for one the server serves itself.
	private sealed record Entry(string? BuilderName, string Name, ISshSftpExtensionHandler? Handler, object? ServiceKey);
}
