// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Represents an exception that is thrown when the connection string provider is not configured.
/// </summary>
[PublicAPI]
public sealed class ConnectionStringProviderNotConfiguredException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ConnectionStringProviderNotConfiguredException" /> class.
	/// </summary>
	public ConnectionStringProviderNotConfiguredException()
		: base("No connection string provider is configured for this container.")
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ConnectionStringProviderNotConfiguredException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public ConnectionStringProviderNotConfiguredException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ConnectionStringProviderNotConfiguredException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public ConnectionStringProviderNotConfiguredException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
