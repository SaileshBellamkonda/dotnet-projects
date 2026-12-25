// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a named connection string is not supported.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ConnectionStringNameNotSupportedException : NotSupportedException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectionStringNameNotSupportedException" /> class.
		/// </summary>
		/// <param name="name">The connection string name.</param>
		/// <param name="providerType">The provider type.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public ConnectionStringNameNotSupportedException(string name, Type providerType)
			: base($"The connection string name '{name}' is not supported by connection string provider '{providerType.FullName}'.")
		{
		}
	}
}
