// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <summary>
/// Represents an exception that is thrown when the Docker configuration file
/// cannot be read successfully.
/// </summary>
[PublicAPI]
public sealed class DockerConfigurationException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="DockerConfigurationException" /> class.
	/// </summary>
	public DockerConfigurationException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerConfigurationException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the error.</param>
	public DockerConfigurationException(string message) : base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerConfigurationException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the error.</param>
	/// <param name="innerException">The exception that is the cause of the current exception.</param>
	public DockerConfigurationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
