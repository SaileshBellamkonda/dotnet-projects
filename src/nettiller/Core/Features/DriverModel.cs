// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The drivers of a service collection and the data attached to them, as the verbs of the drivers scope left them, from which the container builds its driver registry when it is first asked for it.
/// </summary>
/// <remarks>
/// <para>
/// One model lives in a service collection, found by looking for its instance among the descriptors, as the feature log is, and the container seeds it from the built-in drivers when the NetTiller services are registered, so
/// a driver verb that is called later finds it and changes it. It holds the drivers (each with the owner that added it and its group), and the data that was attached to them by name: aliases, file-transfer command sets,
/// platform extensions and detection signatures, each with its owner. The registry is built from it once, when the container resolves it, so a verb that is called after that is not seen by the registry. A collection that never
/// registered the NetTiller services has no model, and the container builds no registry for it.
/// </para>
/// <para>
/// <b>Removal.</b> Removing a driver takes out everything that hangs on it, whoever attached it: the aliases that point at it, the extensions and the detection signatures of its platform, the file-transfer command set that no
/// other driver names any more, and the names of its platform in the template fallbacks of the other drivers. The things that went with it are returned, with the owner of each, so that the caller reports them. What a
/// driver holds in its own description (its aliases, fallbacks, config family and signatures) goes with it without a word. A driver that is added again later has nothing of what hung on the one that went.
/// </para>
/// <para>
/// <b>Attach if present.</b> An extension that a package attached if present (<see cref="ExtensionEntry.IfPresent"/>) is held like any other, with its platform name as it was given, and the registry is built without it when no driver of the model answers to that
/// platform when the registry is built. It is held all the same, so a driver that is added later, whichever call comes first, gets it, and a driver that is removed takes it out like every other extension of its platform. A name that is an alias added by name
/// (<see cref="AliasEntry"/>) answers to the driver of the alias: the entry is attached to that driver when the registry is built, whichever of the alias and the entry was added first, and never dropped without a word. An entry that was attached without the
/// option under such an alias is not moved: the registry reports it as an extension attached under a key that is not the name of its platform.
/// </para>
/// <para>
/// The model is for configuration time. It is not thread-safe, and the registry it builds is a snapshot.
/// </para>
/// </remarks>
internal sealed class DriverModel
{
	/// <summary>The finding about an alias that went with the driver it pointed at.</summary>
	internal const string ALIAS_WENT_WITH_DRIVER = "The alias pointed at a driver that was removed, so it was removed with it.";

	/// <summary>The finding about a platform extension that went with the driver it was attached to.</summary>
	internal const string EXTENSION_WENT_WITH_DRIVER = "The platform extension was attached to a driver that was removed, so it was removed with it.";

	/// <summary>The finding about a detection signature that went with the driver it was attached to.</summary>
	internal const string SIGNATURE_WENT_WITH_DRIVER = "The detection signature was attached to a driver that was removed, so it was removed with it.";

	/// <summary>The finding about a file-transfer command set that went with the last driver that named it.</summary>
	internal const string COMMAND_SET_WENT_WITH_DRIVER = "The file-transfer command set was named only by a driver that was removed, so it was removed with it.";

	/// <summary>The finding about a template fallback that named a platform that was removed.</summary>
	internal const string FALLBACK_WENT_WITH_DRIVER = "A template fallback of this driver named a platform that was removed, so the fallback was removed.";

	private readonly List<DriverEntry> _drivers;

	private readonly List<CommandSetEntry> _commandSets;

	private readonly List<AliasEntry> _aliases = [];

	private readonly List<ExtensionEntry> _extensions = [];

	private readonly List<SignatureEntry> _signatures = [];

	private DriverModel(List<DriverEntry> drivers, List<CommandSetEntry> commandSets)
	{
		_drivers = drivers;
		_commandSets = commandSets;
	}

	/// <summary>Gets the drivers, in the order they were added.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<DriverEntry> Drivers => [.. _drivers];

	/// <summary>Gets the aliases that were added by name.</summary>
	/// <value>A snapshot, in the order they were added.</value>
	internal IReadOnlyList<AliasEntry> Aliases => [.. _aliases];

	/// <summary>Gets the file-transfer command sets.</summary>
	/// <value>A snapshot: the built-in sets first, then the sets that were added.</value>
	internal IReadOnlyList<CommandSetEntry> CommandSets => [.. _commandSets];

	/// <summary>Gets the platform extensions that were attached by name, the removals included.</summary>
	/// <value>A snapshot, in the order they were attached.</value>
	internal IReadOnlyList<ExtensionEntry> Extensions => [.. _extensions];

	/// <summary>Gets the detection signatures that were attached by name.</summary>
	/// <value>A snapshot, in the order they were attached.</value>
	internal IReadOnlyList<SignatureEntry> Signatures => [.. _signatures];

	/// <summary>Creates a model that holds the built-in drivers and the built-in command sets.</summary>
	/// <returns>A new model.</returns>
	internal static DriverModel CreateDefault() =>
		new([.. DefaultDrivers.CreateEntries()], [.. DefaultDrivers.CreateCommandSets().Select(static set => new CommandSetEntry(set, FeatureOwners.CORE))]);

	/// <summary>Finds the model of a service collection without creating it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The model, or <see langword="null"/> only for a service collection that never registered the NetTiller services, which seed the model from the built-in drivers.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static DriverModel? Find(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(DriverModel) && descriptor.ImplementationInstance is DriverModel existing)
			{
				return existing;
			}
		}

		return null;
	}

	/// <summary>Finds the model of a service collection, or creates it and registers it as a singleton.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The model of <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static DriverModel For(IServiceCollection services)
	{
		if (Find(services) is { } existing)
		{
			return existing;
		}

		DriverModel model = CreateDefault();
		services.AddSingleton(model);
		return model;
	}

	/// <summary>Finds the driver whose key is a name.</summary>
	/// <param name="deviceType">The key, trimmed and compared ignoring case.</param>
	/// <returns>The driver, or <see langword="null"/> when no driver has that key. An alias of a driver is not its key.</returns>
	internal DriverEntry? FindDriver(string deviceType) => _drivers.Find(entry => string.Equals(entry.Name, deviceType.Trim(), StringComparison.OrdinalIgnoreCase));

	/// <summary>Finds the driver that answers to a name.</summary>
	/// <param name="name">The name, trimmed and compared ignoring case.</param>
	/// <returns>The driver whose name or alias is <paramref name="name"/>, or <see langword="null"/>.</returns>
	internal DriverEntry? FindByName(string name) => _drivers.Find(entry => entry.HasName(name.Trim()));

	/// <summary>Determines whether a name is taken by a driver, by an alias of a driver or by an alias that was added by name.</summary>
	/// <param name="name">The name, trimmed and compared ignoring case.</param>
	/// <param name="except">The driver to leave out of the search, or <see langword="null"/> to search them all.</param>
	/// <returns><see langword="true"/> when something other than <paramref name="except"/> answers to <paramref name="name"/>.</returns>
	internal bool IsNameTaken(string name, DriverEntry? except) =>
		_drivers.Exists(entry => !ReferenceEquals(entry, except) && entry.HasName(name.Trim())) || _aliases.Exists(alias => string.Equals(alias.Alias, name.Trim(), StringComparison.OrdinalIgnoreCase));

	/// <summary>Adds a driver at the end.</summary>
	/// <param name="entry">The driver.</param>
	internal void AddDriver(DriverEntry entry) => _drivers.Add(entry);

	/// <summary>Removes a driver and everything that hangs on it.</summary>
	/// <param name="entry">The driver, which the model holds.</param>
	/// <returns>The things that went with it, in the order aliases, extensions, signatures, command sets and fallbacks; empty when nothing hung on the driver.</returns>
	internal IReadOnlyList<Dependent> RemoveDriver(DriverEntry entry)
	{
		ArgumentNullException.ThrowIfNull(entry);

		List<Dependent> dependents = [];
		string[] names = [.. entry.Names()];
		_ = _drivers.Remove(entry);

		foreach (AliasEntry alias in _aliases.Where(alias => names.Contains(alias.TargetPlatform, StringComparer.OrdinalIgnoreCase)).ToArray())
		{
			_ = _aliases.Remove(alias);
			dependents.Add(new Dependent(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Alias(alias.Alias), alias.Owner, ALIAS_WENT_WITH_DRIVER, Logged: true));
		}

		foreach (ExtensionEntry extension in _extensions.Where(extension => names.Contains(extension.Platform, StringComparer.OrdinalIgnoreCase)).ToArray())
		{
			_ = _extensions.Remove(extension);
			dependents.Add(new Dependent(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Extension(extension.Platform, extension.Key), extension.Owner, EXTENSION_WENT_WITH_DRIVER, Logged: true));
		}

		foreach (SignatureEntry signature in _signatures.Where(signature => names.Contains(signature.Platform, StringComparer.OrdinalIgnoreCase)).ToArray())
		{
			_ = _signatures.Remove(signature);
			dependents.Add(new Dependent(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature(signature.Platform, signature.Signature), signature.Owner, SIGNATURE_WENT_WITH_DRIVER, Logged: true));
		}

		string? commandSet = entry.Definition.Platform.FileTransferPlatform;
		if (commandSet is not null && !_drivers.Exists(other => string.Equals(other.Definition.Platform.FileTransferPlatform, commandSet, StringComparison.Ordinal)))
		{
			foreach (CommandSetEntry set in _commandSets.Where(set => string.Equals(set.Set.Name, commandSet, StringComparison.Ordinal)).ToArray())
			{
				_ = _commandSets.Remove(set);
				dependents.Add(new Dependent(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.CommandSet(set.Set.Name), set.Owner, COMMAND_SET_WENT_WITH_DRIVER, Logged: true));
			}
		}

		foreach (DriverEntry other in _drivers.Where(other => other.Definition.Platform.TemplateFallbackPlatforms.Any(fallback => names.Contains(fallback, StringComparer.OrdinalIgnoreCase))))
		{
			foreach (string fallback in other.Definition.Platform.TemplateFallbackPlatforms.Where(fallback => names.Contains(fallback, StringComparer.OrdinalIgnoreCase)))
			{
				_ = other.PrunedFallbacks.Add(fallback);
			}

			other.Definition = other.Definition with { Platform = other.Definition.Platform with { TemplateFallbackPlatforms = [.. other.Definition.Platform.TemplateFallbackPlatforms.Where(fallback => !names.Contains(fallback, StringComparer.OrdinalIgnoreCase))] } };
			dependents.Add(new Dependent(FeatureSeams.DRIVER, other.Name, other.Owner, FALLBACK_WENT_WITH_DRIVER, Logged: false));
		}

		return dependents;
	}

	/// <summary>Finds an alias that was added by name.</summary>
	/// <param name="alias">The alias, trimmed and compared ignoring case.</param>
	/// <returns>The alias, or <see langword="null"/>.</returns>
	internal AliasEntry? FindAlias(string alias) => _aliases.Find(entry => string.Equals(entry.Alias, alias.Trim(), StringComparison.OrdinalIgnoreCase));

	/// <summary>Adds an alias.</summary>
	/// <param name="alias">The alias.</param>
	internal void AddAlias(AliasEntry alias) => _aliases.Add(alias);

	/// <summary>Removes an alias.</summary>
	/// <param name="alias">The alias, which the model holds.</param>
	internal void RemoveAlias(AliasEntry alias) => _ = _aliases.Remove(alias);

	/// <summary>Finds a file-transfer command set.</summary>
	/// <param name="name">The name, compared ordinally.</param>
	/// <returns>The command set, or <see langword="null"/>.</returns>
	internal CommandSetEntry? FindCommandSet(string name) => _commandSets.Find(entry => string.Equals(entry.Set.Name, name, StringComparison.Ordinal));

	/// <summary>Adds a file-transfer command set.</summary>
	/// <param name="commandSet">The command set.</param>
	internal void AddCommandSet(CommandSetEntry commandSet) => _commandSets.Add(commandSet);

	/// <summary>Removes a file-transfer command set.</summary>
	/// <param name="commandSet">The command set, which the model holds.</param>
	internal void RemoveCommandSet(CommandSetEntry commandSet) => _ = _commandSets.Remove(commandSet);

	/// <summary>Finds a platform extension that was attached by name.</summary>
	/// <param name="platform">The platform, as <see cref="ResolvePlatform"/> names it.</param>
	/// <param name="key">The key of the extension, compared ignoring case.</param>
	/// <returns>The attachment, which may be a removal, or <see langword="null"/>.</returns>
	internal ExtensionEntry? FindExtension(string platform, string key) =>
		_extensions.Find(entry => string.Equals(entry.Platform, platform, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Key, key, StringComparison.Ordinal));

	/// <summary>Sets a platform extension: the one the model holds for the platform and key is replaced, or a new one is attached.</summary>
	/// <param name="extension">The attachment.</param>
	internal void SetExtension(ExtensionEntry extension)
	{
		int index = _extensions.FindIndex(entry => string.Equals(entry.Platform, extension.Platform, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Key, extension.Key, StringComparison.Ordinal));
		if (index >= 0)
		{
			_extensions[index] = extension;
		}
		else
		{
			_extensions.Add(extension);
		}
	}

	/// <summary>Removes a platform extension attachment.</summary>
	/// <param name="extension">The attachment, which the model holds.</param>
	internal void RemoveExtension(ExtensionEntry extension) => _ = _extensions.Remove(extension);

	/// <summary>Finds a detection signature that was attached by name.</summary>
	/// <param name="platform">The platform, as <see cref="ResolvePlatform"/> names it.</param>
	/// <param name="signature">The signature, compared by value.</param>
	/// <returns>The attachment, or <see langword="null"/>.</returns>
	internal SignatureEntry? FindSignature(string platform, DetectionSignature signature) =>
		_signatures.Find(entry => string.Equals(entry.Platform, platform, StringComparison.OrdinalIgnoreCase) && entry.Signature.Equals(signature));

	/// <summary>Attaches a detection signature.</summary>
	/// <param name="signature">The attachment.</param>
	internal void AddSignature(SignatureEntry signature) => _signatures.Add(signature);

	/// <summary>Removes a detection signature attachment.</summary>
	/// <param name="signature">The attachment, which the model holds.</param>
	internal void RemoveSignature(SignatureEntry signature) => _ = _signatures.Remove(signature);

	/// <summary>Names the platform that a name stands for.</summary>
	/// <param name="platform">The platform as an attachment normalizes it: lower case.</param>
	/// <returns>The name of the driver that answers to <paramref name="platform"/>, or <paramref name="platform"/> itself when no driver does, so that an attachment made before its driver is added is found when the driver arrives.</returns>
	internal string ResolvePlatform(string platform) => FindByName(platform)?.Name ?? platform;

	/// <summary>Builds the driver registry from what the model holds.</summary>
	/// <returns>A frozen registry.</returns>
	internal DeviceDriverRegistry Build()
	{
		DeviceDriverRegistryBuilder builder = new();
		foreach (DriverEntry entry in _drivers)
		{
			entry.AddTo(builder);
		}

		foreach (CommandSetEntry set in _commandSets)
		{
			_ = builder.AddFileTransferCommandSet(set.Set);
		}

		foreach (AliasEntry alias in _aliases)
		{
			_ = builder.AddAlias(alias.Alias, alias.Target);
		}

		foreach (ExtensionEntry extension in _extensions)
		{
			// An entry that was attached if present is held for a platform that a driver may add later, and goes to the registry only when a driver answers to its platform now, so that no one reports it as an extension that no driver takes. An alias that was
			// added by name is not a name that FindByName knows, so the entry under one is attached to the platform of the alias, and is left out only when neither a driver nor an alias answers to its platform.
			string platform = extension.Platform;
			if (extension.IfPresent && FindByName(platform) is null)
			{
				if (FindAlias(platform) is not { } alias)
				{
					continue;
				}

				platform = alias.TargetPlatform;
			}

			_ = builder.Attach(new PlatformExtensionAttachment(platform, extension.Key, extension.Extension));
		}

		foreach (SignatureEntry signature in _signatures)
		{
			_ = builder.Attach(new PlatformSignatureAttachment(signature.Platform, signature.Signature));
		}

		return builder.Build();
	}

	/// <summary>An alias that was added by name.</summary>
	/// <param name="Alias">The alias, as the registry key it becomes.</param>
	/// <param name="Target">The key of the driver the alias was added for, as it was given.</param>
	/// <param name="TargetPlatform">The name of the driver that key belonged to when the alias was added.</param>
	/// <param name="Owner">The package that added the alias.</param>
	internal sealed record AliasEntry(string Alias, string Target, string TargetPlatform, string Owner);

	/// <summary>A file-transfer command set.</summary>
	/// <param name="Set">The command set.</param>
	/// <param name="Owner">The package that added it; the library for the built-in sets.</param>
	internal sealed record CommandSetEntry(FileTransferCommandSet Set, string Owner);

	/// <summary>A platform extension that was attached by name, or the removal of one the description holds.</summary>
	/// <param name="Platform">The name of the platform, as <see cref="ResolvePlatform"/> named it.</param>
	/// <param name="Key">The key of the extension.</param>
	/// <param name="Extension">The extension, or <see langword="null"/> when the attachment removes the entry the description holds under the key.</param>
	/// <param name="Owner">The package that attached it.</param>
	internal sealed record ExtensionEntry(string Platform, string Key, IPlatformExtension? Extension, string Owner)
	{
		/// <summary>Gets whether the attachment may be left out of the registry, without a problem, when no driver of the model answers to its platform.</summary>
		/// <value><see langword="false"/> for an attachment that a host made, which is a problem when no driver takes it; <see langword="true"/> for one that was attached if present.</value>
		internal bool IfPresent { get; init; }
	}

	/// <summary>A detection signature that was attached by name.</summary>
	/// <param name="Platform">The name of the platform, as <see cref="ResolvePlatform"/> named it.</param>
	/// <param name="Signature">The signature.</param>
	/// <param name="Owner">The package that attached it.</param>
	internal sealed record SignatureEntry(string Platform, DetectionSignature Signature, string Owner);

	/// <summary>Something that went with a driver that was removed.</summary>
	/// <param name="Seam">The seam the thing is recorded on.</param>
	/// <param name="Key">The key of the thing on that seam.</param>
	/// <param name="Owner">The package that owned the thing.</param>
	/// <param name="Text">The fixed text of the information about it.</param>
	/// <param name="Logged">Whether a record of the thing is in the feature log, so that its removal is recorded too.</param>
	internal readonly record struct Dependent(string Seam, string Key, string Owner, string Text, bool Logged);
}
