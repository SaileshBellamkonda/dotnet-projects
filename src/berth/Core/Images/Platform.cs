// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Images
{
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents a container platform identifier.
	/// </summary>
	/// <remarks>
	/// The supported format for a platform value is:
	/// <c>&lt;os&gt;|&lt;arch&gt;|&lt;os&gt;/&lt;arch&gt;[/&lt;variant&gt;]</c>.
	///
	/// You can provide either the operating system or the architecture or both.
	/// For more details, see <see href="https://github.com/containerd/platforms">containerd/platforms</see>.
	/// </remarks>
	[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "The struct only carries a value to the image; equality would add public API.")]
	[PublicAPI]
	public readonly struct Platform
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Platform" /> struct.
		/// </summary>
		/// <param name="value">The platform identifier.</param>
		[PublicAPI]
		public Platform([CanBeNull] string? value)
		{
			Value = value;
		}

		/// <summary>
		/// Gets the platform identifier.
		/// </summary>
		/// <remarks>
		/// A string representing the container platform in <c>containerd/platforms</c> format, or
		/// <c>null</c> if no platform was specified.
		/// </remarks>
		[PublicAPI]
		[CanBeNull]
		public string? Value { get; }
	}
}
