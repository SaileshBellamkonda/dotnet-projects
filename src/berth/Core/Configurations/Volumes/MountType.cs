// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <summary>
/// Docker mount type.
/// </summary>
[PublicAPI]
public readonly record struct MountType
{
	/// <summary>
	/// The 'bind' mount type.
	/// </summary>
	[PublicAPI]
	public static readonly MountType Bind = new("bind");

	/// <summary>
	/// The 'volume' mount type.
	/// </summary>
	[PublicAPI]
	public static readonly MountType Volume = new("volume");

	/// <summary>
	/// The 'tmpfs' mount type.
	/// </summary>
	[PublicAPI]
	public static readonly MountType Tmpfs = new("tmpfs");

	/// <summary>
	/// The 'npipe' mount type.
	/// </summary>
	[PublicAPI]
	public static readonly MountType NamedPipe = new("npipe");

	/// <summary>
	/// Initializes a new instance of the <see cref="MountType" /> struct.
	/// </summary>
	/// <param name="type">The mount type.</param>
	private MountType(string type)
	{
		Type = type;
	}

	/// <summary>
	/// Gets the mount type.
	/// </summary>
	[PublicAPI]
	public string Type { get; }
}
