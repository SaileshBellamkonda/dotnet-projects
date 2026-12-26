// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using JetBrains.Annotations;

	/// <summary>
	/// Docker mount access mode.
	/// </summary>
	[PublicAPI]
	public readonly record struct AccessMode
	{
		/// <summary>
		/// Gets access modes ReadOnly.
		/// </summary>
		[PublicAPI]
		public static readonly AccessMode ReadOnly = new AccessMode("ro");

		/// <summary>
		/// Gets access modes ReadWrite.
		/// </summary>
		[PublicAPI]
		public static readonly AccessMode ReadWrite = new AccessMode("rw");

		/// <summary>
		/// Initializes a new instance of the <see cref="AccessMode" /> struct.
		/// </summary>
		/// <param name="value">The volume access mode.</param>
		private AccessMode(string value)
		{
			Value = value;
		}

		/// <summary>
		/// Gets the string representation of the Docker volume access mode.
		/// </summary>
		[PublicAPI]
		[NotNull]
		public string Value { get; }
	}
}
