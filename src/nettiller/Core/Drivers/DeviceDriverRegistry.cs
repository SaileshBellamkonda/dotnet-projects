// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Maps device types to drivers: an immutable, thread-safe lookup.
/// </summary>
/// <remarks>
/// <para>
/// Device types are matched case-insensitively, and the registry is keyed by base device type only: a key names a platform (<c>cisco_ios</c>, or one of its aliases such as <c>cisco_xe</c>), never a protocol. The session
/// protocol of a call comes from the credential domain that makes it, and a call is accepted when the platform of its device type accepts the login style of that protocol (<see cref="PlatformDescriptor.AcceptedLogins"/>), whatever the
/// protocol is named. A device type that is not registered, a name with a suffix such as <c>cisco_ios_ssh</c> included, raises <see cref="DeviceUnsupportedException"/>; so does a call over a protocol whose login style the platform
/// does not accept, and a call from a credential domain that selected no protocol.
/// </para>
/// <para>
/// <see cref="Default"/> is the frozen registry of the library alone, which no container hands out: the generic platform, which the keys <c>generic</c>, <c>generic_termserver</c> and <c>terminal_server</c> name, the platform of a
/// device without a shell, <c>endpoint_only</c>, and no driver of a platform that a package supplies. <c>AddNetTiller</c> seeds the driver model of its container with the same two drivers, and a host adds the drivers of the platforms it serves, and customizes the model, with the verbs of the drivers scope (<c>ConfigureDrivers</c>: the <c>Add...Driver</c> verbs of the
/// packages that supply the drivers, or <c>AddDefaultDrivers</c>); the container builds its own registry from the model when it first resolves the registry. Each resolution creates a new driver instance, so drivers may hold per-session state.
/// </para>
/// <para>
/// The registry also holds the file-transfer command sets (<see cref="TryGetFileTransferCommandSet"/>), the device commands of a file transfer, by the name a platform descriptor gives
/// (<see cref="PlatformDescriptor.FileTransferPlatform"/>). They are registered next to the drivers, with <c>AddFileTransferCommandSet</c> of the drivers scope, and one instance serves every transfer.
/// </para>
/// </remarks>
public sealed class DeviceDriverRegistry
{
	/// <summary>The sentence that ends the text of the refusal of a device type that is not registered: where a driver beyond the generic one comes from.</summary>
	private const string UNSUPPORTED_DEVICE_TYPE_HINT = "Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.";

	private static readonly Lazy<DeviceDriverRegistry> _default = new(() => DefaultDrivers.CreateBuilder().Build());

	private readonly FrozenDictionary<string, DriverRegistration> _registrations;

	private readonly FrozenDictionary<string, FileTransferCommandSet> _fileTransferCommandSets;

	private readonly PlatformExtensionOverlay? _extensions;

	internal DeviceDriverRegistry(
		FrozenDictionary<string, DriverRegistration> registrations,
		FrozenDictionary<string, FileTransferCommandSet> fileTransferCommandSets,
		PlatformExtensionOverlay? extensions = null)
	{
		_registrations = registrations;
		_fileTransferCommandSets = fileTransferCommandSets;
		_extensions = extensions;
		DeviceTypes = [.. registrations.Keys.Order(StringComparer.Ordinal)];
	}

	/// <summary>Gets the registry of the library alone: the generic platform, the platform of a device without a shell and no driver of a platform that a package supplies.</summary>
	/// <value>A frozen registry shared by the process, which holds the three keys of the generic platform and <c>endpoint_only</c>.</value>
	public static DeviceDriverRegistry Default => _default.Value;

	/// <summary>Gets every registered device type in ordinal order.</summary>
	/// <value>A read-only list of the base device types and aliases as registered (lower case for the built-in drivers).</value>
	public IReadOnlyList<string> DeviceTypes { get; }

	/// <summary>Creates a builder that starts with every registration of <see cref="Default"/>.</summary>
	/// <returns>A new builder.</returns>
	internal static DeviceDriverRegistryBuilder CreateBuilder() => DefaultDrivers.CreateBuilder();

	/// <summary>Creates a builder that starts empty.</summary>
	/// <returns>A new, empty builder.</returns>
	/// <remarks>The builder holds no driver and no file-transfer command set: a transfer to a device whose descriptor names a command set is refused until the command set is added, as the vendor package that supplies the driver does with its own.</remarks>
	internal static DeviceDriverRegistryBuilder CreateEmptyBuilder() => new();

	/// <summary>Creates a builder that starts with every registration of this registry.</summary>
	/// <returns>A new builder that also starts with the extensions and the detection signatures attached to this registry (<see cref="DeviceDriverRegistryBuilder.AddExtension"/>).</returns>
	internal DeviceDriverRegistryBuilder ToBuilder() => new(_registrations, _fileTransferCommandSets, _extensions?.Attachments, _extensions?.Signatures);

	/// <summary>Returns whether a device type is registered.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns><see langword="true"/> when a driver is registered for <paramref name="deviceType"/>.</returns>
	public bool IsSupported(string? deviceType) =>
		!string.IsNullOrWhiteSpace(deviceType) && _registrations.ContainsKey(Normalize(deviceType));

	/// <summary>Creates the driver for a device type.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c>.</param>
	/// <param name="driver">The new driver when found.</param>
	/// <returns><see langword="true"/> when a driver is registered for <paramref name="deviceType"/>.</returns>
	public bool TryResolve(string? deviceType, [NotNullWhen(true)] out DeviceDriver? driver)
	{
		if (!string.IsNullOrWhiteSpace(deviceType) && _registrations.TryGetValue(Normalize(deviceType), out DriverRegistration registration))
		{
			driver = registration.Factory();
			return true;
		}

		driver = null;
		return false;
	}

	/// <summary>Creates the driver for a device type.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c>.</param>
	/// <returns>A new driver instance.</returns>
	/// <exception cref="DeviceUnsupportedException">Thrown when no driver is registered for <paramref name="deviceType"/>.</exception>
	public DeviceDriver Resolve(string deviceType)
	{
		if (TryResolve(deviceType, out DeviceDriver? driver))
		{
			return driver;
		}

		throw UnsupportedDeviceType(deviceType);
	}

	/// <summary>Checks that a device type is registered and that its platform accepts the login style of the session protocol of a credential domain, without creating a driver for the call.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c>.</param>
	/// <param name="transport">The descriptor of the session protocol of the credential domain, or <see langword="null"/> when the domain selected none.</param>
	/// <returns><paramref name="transport"/>, which is not <see langword="null"/>.</returns>
	/// <exception cref="DeviceUnsupportedException">No driver is registered for <paramref name="deviceType"/>, the domain
	/// selected no protocol, or the platform does not accept the login style of the protocol; the message is fixed in the
	/// last two cases (<see cref="ProtocolSupport.NO_PROTOCOL"/> and
	/// <see cref="ProtocolSupport.NOT_SUPPORTED"/>).</exception>
	/// <remarks>The device type is judged first, then the protocol of the domain, so that a domain without a protocol is
	/// told so for a device type that exists and not for one that does not. The login styles are those of the description
	/// that the registration created once and kept (see <see cref="TryGetPlatform"/>), so a call is judged without a driver
	/// being created.</remarks>
	internal TransportDescriptor RequireProtocol(string deviceType, TransportDescriptor? transport)
	{
		if (!TryFind(deviceType, out DriverRegistration registration))
		{
			throw UnsupportedDeviceType(deviceType);
		}

		return ProtocolSupport.Require(registration.Platform, transport);
	}

	/// <summary>Gets the description of the platform that a device type names.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c> or an alias such as <c>cisco_xe</c>.</param>
	/// <param name="platform">The descriptor when found.</param>
	/// <returns><see langword="true"/> when <paramref name="deviceType"/> names a platform of this registry.</returns>
	/// <remarks>
	/// <para>
	/// The device type is trimmed and matched without regard to case; only a registered key is found, so a name with a suffix that is not a key (<c>cisco_ios_ssh</c>) names no platform. The lookup answers which
	/// platform a name stands for, not whether a session can be opened with it over the protocol of a credential domain: the login styles in <see cref="PlatformDescriptor.AcceptedLogins"/> decide that.
	/// </para>
	/// <para>
	/// It returns the descriptor of every registered key, including an alias that a part of the descriptor does not apply to: <c>cisco_ioswlc</c> returns the descriptor of <c>cisco_ios</c>.
	/// </para>
	/// <para>
	/// The descriptor comes from the driver that the registration creates. The registration creates it once, on the first lookup of any of its keys, and keeps the descriptor, so a lookup neither creates a driver nor
	/// validates a descriptor again. An exception that the factory throws is thrown by the lookup; the first failure is kept and thrown again by every later lookup of that registration, whereas <see cref="Resolve"/>
	/// calls the factory again each time.
	/// </para>
	/// <para>
	/// When the registry was built with extensions or detection signatures attached to a platform (<c>AddPlatformExtension</c> and <c>AddDetectionSignature</c> of the drivers scope), the descriptor of that
	/// platform is returned with them in <see cref="PlatformDescriptor.Extensions"/> and <see cref="PlatformDescriptor.Detection"/>: a copy that this registry makes once for each descriptor object that its registrations create, and keeps. A driver that returns one
	/// static descriptor, as the built-in drivers do, makes that one instance for all its keys; registrations that each create a descriptor of their own (equal or not) each get a merged copy of their own, which
	/// holds the same extensions. The descriptor of the registration is not changed, and a registry that has no extension returns it as it is. The driver that <see cref="Resolve"/> creates reports its own
	/// descriptor, without the attachments.
	/// </para>
	/// </remarks>
	public bool TryGetPlatform(string? deviceType, [NotNullWhen(true)] out PlatformDescriptor? platform)
	{
		if (TryFind(deviceType, out DriverRegistration registration))
		{
			platform = _extensions is null ? registration.Platform : _extensions.Apply(registration.Platform);
			return true;
		}

		platform = null;
		return false;
	}

	/// <summary>Finds the problems of the extensions that were attached to the platforms of this registry.</summary>
	/// <returns>
	/// A fixed message per problem, without repeats; empty when no extension was attached or all of them are sound. A platform that no driver of the registry is registered under, a key that is registered but whose
	/// driver describes another platform (the message names the platform to attach to), and two different values added to one key of a platform with no replacement to choose, are the problems. A message quotes the
	/// platform and the key, which follow their grammars, and never a value.
	/// </returns>
	/// <remarks>
	/// Only the drivers of the platforms the extensions target are created (a registration creates its descriptor once and keeps it), so a registry without extensions creates none. An exception that the factory of
	/// such a driver throws is thrown by this call, as it is by <see cref="TryGetPlatform"/>. The registry never throws for a problem: an extension that cannot be applied is left out of the descriptor, and a host that
	/// wants to know checks here, which is what the validation of the options of NetTiller does for the registry of a container.
	/// </remarks>
	public IReadOnlyList<string> VerifyExtensions() =>
		_extensions is null ? [] : _extensions.Verify(target => TryFind(target, out DriverRegistration registration) ? registration.Platform : null);

	/// <summary>Finds the command set of a file transfer by the name a platform descriptor gives.</summary>
	/// <param name="name">The name from <see cref="PlatformDescriptor.FileTransferPlatform"/>, or <see langword="null"/> for a platform without file transfer.</param>
	/// <param name="commandSet">The command set, when there is one.</param>
	/// <returns><see langword="true"/> when the registry holds a command set whose <see cref="FileTransferCommandSet.Name"/> equals <paramref name="name"/>.</returns>
	/// <remarks>
	/// <para>
	/// The name is compared ordinally, so it is case-sensitive, unlike a device type. Which devices can transfer files is data on the descriptor: a platform that names a command set the registry holds can, and a platform
	/// that names none, or one the registry does not hold, cannot (a transfer is refused with <see cref="DeviceUnsupportedException"/>). The registry cannot check a descriptor against the command sets, because it creates its
	/// drivers on demand.
	/// </para>
	/// </remarks>
	public bool TryGetFileTransferCommandSet(string? name, [NotNullWhen(true)] out FileTransferCommandSet? commandSet)
	{
		if (name is null)
		{
			commandSet = null;
			return false;
		}

		return _fileTransferCommandSets.TryGetValue(name, out commandSet);
	}

	internal static string Normalize(string deviceType) => deviceType.Trim();

	private static DeviceUnsupportedException UnsupportedDeviceType(string? deviceType) =>
		new($"Unsupported device type '{deviceType}'. See {nameof(DeviceDriverRegistry)}.{nameof(DeviceTypes)} for the supported device types. {UNSUPPORTED_DEVICE_TYPE_HINT}");

	// The registered key as it is, and nothing else: a name with a suffix that is not a key names no platform.
	private bool TryFind(string? deviceType, out DriverRegistration registration)
	{
		registration = default;
		return !string.IsNullOrWhiteSpace(deviceType) && _registrations.TryGetValue(Normalize(deviceType), out registration);
	}
}
