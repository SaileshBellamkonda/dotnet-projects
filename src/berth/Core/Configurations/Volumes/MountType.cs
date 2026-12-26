// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using JetBrains.Annotations;

	/// <summary>
	/// Docker mount type.
	/// </summary>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "The struct only carries a value to the engine; equality would add public API.")]
	[PublicAPI]
	public readonly struct MountType
	{
		/// <summary>
		/// The 'bind' mount type.
		/// </summary>
		[PublicAPI]
		public static readonly MountType Bind = new MountType("bind");

		/// <summary>
		/// The 'volume' mount type.
		/// </summary>
		[PublicAPI]
		public static readonly MountType Volume = new MountType("volume");

		/// <summary>
		/// The 'tmpfs' mount type.
		/// </summary>
		[PublicAPI]
		public static readonly MountType Tmpfs = new MountType("tmpfs");

		/// <summary>
		/// The 'npipe' mount type.
		/// </summary>
		[PublicAPI]
		public static readonly MountType NamedPipe = new MountType("npipe");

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
		[NotNull]
		public string Type { get; }
	}
}
