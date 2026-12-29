// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Represents an exception that is thrown when a named connection string is not supported.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ConnectionStringNameNotSupportedException" /> class.
/// </remarks>
/// <param name="name">The connection string name.</param>
/// <param name="providerType">The provider type.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[PublicAPI]
public sealed class ConnectionStringNameNotSupportedException(string name, Type providerType) : NotSupportedException($"The connection string name '{name}' is not supported by connection string provider '{(providerType ?? throw new ArgumentNullException(nameof(providerType))).FullName}'.")
{
}
