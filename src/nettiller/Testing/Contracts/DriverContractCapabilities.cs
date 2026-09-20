// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What a driver declares about itself, stated by its harness: whether it is the generic platform, which platform extensions it carries, and whether it has template platforms and a file-transfer command set.
/// </summary>
/// <remarks>
/// The declarations about data a platform may or may not have are checked against the descriptor in both directions: a platform that declares it has none must carry none, and a platform that declares it has
/// some must carry valid ones. <see cref="HasTemplates"/> and <see cref="HasFileTransfer"/> are <see langword="required"/>, so a harness states each on purpose; a platform that carries no extension lists none. A
/// part that was left out by accident fails, and so does one that was added without being declared.
/// </remarks>
public sealed class DriverContractCapabilities
{
	/// <summary>Gets whether the platform is the generic one: what a device is when nothing else is known, with no detection signature.</summary>
	/// <value><see langword="false"/> by default: a platform that can be recognized carries at least one detection signature.</value>
	public bool IsGeneric { get; init; }

	/// <summary>Gets the keys of the platform extensions that the platform carries.</summary>
	/// <value>
	/// Empty by default: the platform carries no extension. Otherwise the keys of <see cref="PlatformDescriptor.Extensions"/> as the registry answers the platform
	/// (<see cref="DeviceDriverRegistry.TryGetPlatform"/>): the extensions its descriptor declares with <see cref="PlatformDescriptor.WithExtension"/> and those attached to it in the registry, compared without regard
	/// to order. A key the platform carries and the list lacks, and a key of the list the platform lacks, fail the scenario. A use case whose data about a built-in platform is held outside the descriptor lists nothing.
	/// </value>
	public IReadOnlyCollection<string> ExtensionKeys { get; init; } = [];

	/// <summary>Gets whether the templates of the platform exist, under its own template platform or under a fallback.</summary>
	/// <value><see langword="true"/> when a parser template platform of the device types resolves; <see langword="false"/> declares that the platform has no templates.</value>
	public required bool HasTemplates { get; init; }

	/// <summary>Gets whether the descriptor names a file-transfer command set.</summary>
	/// <value><see langword="true"/> when <see cref="PlatformDescriptor.FileTransferPlatform"/> is set and the registry holds that command set; <see langword="false"/> declares that the platform cannot transfer files.</value>
	public required bool HasFileTransfer { get; init; }
}
