// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Builds a <see cref="DeviceDriverRegistry"/>, one key for each base device type and alias.
/// </summary>
/// <remarks>
/// <para>
/// The builder is the implementation behind the drivers scope: the verbs of <see cref="IDriversBuilder"/> record what a host and the packages asked for in the driver model, and the model replays it into a builder when the
/// container first needs the registry. A host does not use it. Registering a key that already exists replaces it. The builder is not thread-safe.
/// </para>
/// <para>
/// A key names a platform and nothing else: the registry keeps no kind of connection for it, because the session protocol comes from the credential domain of a call and the platform lists the login styles it accepts
/// (<see cref="PlatformDescriptor.AcceptedLogins"/>).
/// </para>
/// <para>
/// The device commands of a file transfer are registered next to the drivers, by name (<see cref="AddFileTransferCommandSet"/>), so that a plug-in adds a driver and the command set its descriptor names in one
/// callback.
/// </para>
/// <para>
/// Data about a platform that a package built on NetTiller owns is attached with <see cref="AddExtension"/> and <see cref="Attach(PlatformExtensionAttachment)"/>, to a platform the registry holds or will hold, without changing the
/// driver or its descriptor.
/// </para>
/// </remarks>
internal sealed class DeviceDriverRegistryBuilder
{
	private readonly Dictionary<string, DriverRegistration> _registrations;

	private readonly Dictionary<string, FileTransferCommandSet> _fileTransferCommandSets;

	private readonly List<PlatformExtensionAttachment> _attachments;

	private readonly List<PlatformSignatureAttachment> _signatures;

	/// <summary>Initializes a new instance of the <see cref="DeviceDriverRegistryBuilder"/> class that starts empty.</summary>
	public DeviceDriverRegistryBuilder()
	{
		_registrations = new Dictionary<string, DriverRegistration>(StringComparer.OrdinalIgnoreCase);
		_fileTransferCommandSets = new Dictionary<string, FileTransferCommandSet>(StringComparer.Ordinal);
		_attachments = [];
		_signatures = [];
	}

	internal DeviceDriverRegistryBuilder(
		IEnumerable<KeyValuePair<string, DriverRegistration>> existing,
		IEnumerable<KeyValuePair<string, FileTransferCommandSet>> existingCommandSets,
		IEnumerable<PlatformExtensionAttachment>? existingAttachments = null,
		IEnumerable<PlatformSignatureAttachment>? existingSignatures = null)
	{
		_registrations = new Dictionary<string, DriverRegistration>(existing, StringComparer.OrdinalIgnoreCase);
		_fileTransferCommandSets = new Dictionary<string, FileTransferCommandSet>(existingCommandSets, StringComparer.Ordinal);
		_attachments = [.. existingAttachments ?? []];
		_signatures = [.. existingSignatures ?? []];
	}

	/// <summary>Registers a driver for a device type.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c>.</param>
	/// <param name="factory">Creates a new driver instance for each session.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceType"/> is empty.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <remarks>Only that key is registered. A device type that was registered before is replaced.</remarks>
	public DeviceDriverRegistryBuilder Add(string deviceType, Func<DeviceDriver> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(factory);

		_registrations[DeviceDriverRegistry.Normalize(deviceType)] = new DriverRegistration(factory);
		return this;
	}

	/// <summary>Registers an alias that resolves like an existing device type.</summary>
	/// <param name="alias">The new device type.</param>
	/// <param name="existingDeviceType">A device type that is already registered.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentException">Thrown when either value is empty.</exception>
	/// <exception cref="DeviceUnsupportedException">Thrown when <paramref name="existingDeviceType"/> is not registered.</exception>
	/// <remarks>The alias shares the registration of <paramref name="existingDeviceType"/>, so the driver of the alias is the driver of its target.</remarks>
	public DeviceDriverRegistryBuilder AddAlias(string alias, string existingDeviceType)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);
		ArgumentException.ThrowIfNullOrWhiteSpace(existingDeviceType);

		string existingKey = DeviceDriverRegistry.Normalize(existingDeviceType);
		if (!_registrations.TryGetValue(existingKey, out DriverRegistration registration))
		{
			throw new DeviceUnsupportedException($"Cannot alias '{alias}': device type '{existingDeviceType}' is not registered.");
		}

		_registrations[DeviceDriverRegistry.Normalize(alias)] = registration;
		return this;
	}

	/// <summary>Removes a device type.</summary>
	/// <param name="deviceType">The device type to remove.</param>
	/// <returns>This builder.</returns>
	public DeviceDriverRegistryBuilder Remove(string deviceType)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		_ = _registrations.Remove(DeviceDriverRegistry.Normalize(deviceType));
		return this;
	}

	/// <summary>Registers the command set of a file transfer under its name.</summary>
	/// <param name="commandSet">The command set; a platform descriptor selects it with <see cref="PlatformDescriptor.FileTransferPlatform"/> equal to its <see cref="FileTransferCommandSet.Name"/>.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="commandSet"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the name of <paramref name="commandSet"/> is empty or blank.</exception>
	/// <remarks>
	/// <para>
	/// A command set whose name is already registered replaces it; names are compared ordinally. The instance is kept and shared by every transfer, so
	/// it holds no state of a transfer. A command set is independent of the drivers: the registry does not check that a driver names it, or that a name a descriptor gives is registered.
	/// </para>
	/// <para>
	/// A builder from <see cref="DeviceDriverRegistry.CreateBuilder"/> or <see cref="DeviceDriverRegistry.ToBuilder"/> starts with the command sets of its registry; one from
	/// <see cref="DeviceDriverRegistry.CreateEmptyBuilder"/> or the constructor starts with none. The registry of the library holds none either, so a host that registers drivers whose descriptors name a command set adds that command set too: a vendor package
	/// adds the set of its platforms together with its driver.
	/// </para>
	/// </remarks>
	public DeviceDriverRegistryBuilder AddFileTransferCommandSet(FileTransferCommandSet commandSet)
	{
		ArgumentNullException.ThrowIfNull(commandSet);
		ArgumentException.ThrowIfNullOrWhiteSpace(commandSet.Name, nameof(commandSet));

		_fileTransferCommandSets[commandSet.Name] = commandSet;
		return this;
	}

	/// <summary>Adds an extension to a platform.</summary>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extension">The extension; it is held under its <see cref="IPlatformExtension.Key"/>.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> or <paramref name="extension"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="platform"/> is blank or not a platform name, the key of <paramref name="extension"/> does not follow the grammar of a key, or <paramref name="extension"/> does not
	/// validate. The message names the rule that is broken and never quotes the platform; the key is quoted only inside the <c>Extensions[key]</c> path of the message about an extension that does not validate, after the
	/// key has passed the grammar of a key.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The extension is shown by <see cref="DeviceDriverRegistry.TryGetPlatform"/> in <see cref="PlatformDescriptor.Extensions"/> of every key of the platform. It is applied when a descriptor is read, to the platform
	/// that has this name or alias, so it does not matter whether the driver is added before or after this call, or removed and added again. The descriptor of the driver is not changed, and neither is another registry
	/// that shares it.
	/// </para>
	/// <para>
	/// Per platform and key the last attachment wins; an attachment beats the entry the descriptor holds under the same key. Two different values added to one key are a conflict that
	/// <see cref="DeviceDriverRegistry.VerifyExtensions"/> reports (the last one is used meanwhile); equal values are one. Whether the platform exists is not checked here, for the driver may be
	/// added later; <see cref="DeviceDriverRegistry.VerifyExtensions"/> checks it.
	/// </para>
	/// </remarks>
	public DeviceDriverRegistryBuilder AddExtension(string platform, IPlatformExtension extension) => Attach(PlatformExtensionAttachment.Create(platform, extension));

	/// <summary>Creates the immutable registry.</summary>
	/// <returns>A frozen registry containing the current registrations and extensions; a later call on this builder does not change it.</returns>
	public DeviceDriverRegistry Build() =>
		new(
			_registrations.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			_fileTransferCommandSets.ToFrozenDictionary(StringComparer.Ordinal),
			_attachments.Count == 0 && _signatures.Count == 0 ? null : new PlatformExtensionOverlay([.. _attachments], [.. _signatures]));

	/// <summary>Adds an attachment that was checked when it was created.</summary>
	/// <param name="attachment">The attachment.</param>
	/// <returns>This builder.</returns>
	internal DeviceDriverRegistryBuilder Attach(PlatformExtensionAttachment attachment)
	{
		_attachments.Add(attachment);
		return this;
	}

	/// <summary>Adds a detection signature to a platform.</summary>
	/// <param name="attachment">The attachment, which has been validated.</param>
	/// <returns>This builder.</returns>
	internal DeviceDriverRegistryBuilder Attach(PlatformSignatureAttachment attachment)
	{
		_signatures.Add(attachment);
		return this;
	}
}
