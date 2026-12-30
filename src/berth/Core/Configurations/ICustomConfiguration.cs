// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations;

/// <summary>
/// A Berth custom configuration.
/// </summary>
internal interface ICustomConfiguration
{
	/// <summary>
	/// Gets the Docker API version custom configuration.
	/// </summary>
	/// <returns>The Docker API version custom configuration.</returns>
	[CanBeNull]
	Version? GetDockerApiVersion();

	/// <summary>
	/// Gets the Docker config custom configuration.
	/// </summary>
	/// <returns>The Docker config custom configuration.</returns>
	[CanBeNull]
	string? GetDockerConfig();

	/// <summary>
	/// Gets the Docker host custom configuration.
	/// </summary>
	/// <returns>The Docker host custom configuration.</returns>
	[CanBeNull]
	Uri? GetDockerHost();

	/// <summary>
	/// Gets the Docker context custom configuration.
	/// </summary>
	/// <returns>The Docker context custom configuration.</returns>
	[CanBeNull]
	string? GetDockerContext();

	/// <summary>
	/// Gets the Docker host override custom configuration.
	/// </summary>
	/// <returns>The Docker host override custom configuration.</returns>
	[CanBeNull]
	string? GetDockerHostOverride();

	/// <summary>
	/// Gets the Docker socket override custom configuration.
	/// </summary>
	/// <returns>The Docker socket override custom configuration.</returns>
	[CanBeNull]
	string? GetDockerSocketOverride();

	/// <summary>
	/// Gets the Docker registry authentication custom configuration.
	/// </summary>
	/// <returns>The Docker authentication custom configuration.</returns>
	[CanBeNull]
	JsonDocument? GetDockerAuthConfig();

	/// <summary>
	/// Gets the Docker certificates path custom configuration.
	/// </summary>
	/// <returns>The Docker certificates path custom configuration.</returns>
	[CanBeNull]
	string? GetDockerCertPath();

	/// <summary>
	/// Gets the Docker TLS custom configuration.
	/// </summary>
	/// <returns>The Docker TLS custom configuration.</returns>
	bool GetDockerTls();

	/// <summary>
	/// Gets the Docker TLS verify custom configuration.
	/// </summary>
	/// <returns>The Docker TLS verify custom configuration.</returns>
	bool GetDockerTlsVerify();

	/// <summary>
	/// Gets the cleanup disabled custom configuration.
	/// </summary>
	/// <returns>The cleanup disabled custom configuration.</returns>
	bool GetCleanupDisabled();

	/// <summary>
	/// Gets the Docker Hub image name prefix custom configuration.
	/// </summary>
	/// <returns>The Docker Hub image name prefix custom configuration.</returns>
	[CanBeNull]
	string? GetHubImageNamePrefix();

	/// <summary>
	/// Gets the wait strategy retries custom configuration.
	/// </summary>
	/// <returns>The wait strategy retries custom configuration.</returns>
	[CanBeNull]
	ushort? GetWaitStrategyRetries();

	/// <summary>
	/// Gets the wait strategy interval custom configuration.
	/// </summary>
	/// <returns>The wait strategy interval custom configuration.</returns>
	[CanBeNull]
	TimeSpan? GetWaitStrategyInterval();

	/// <summary>
	/// Gets the wait strategy timeout custom configuration.
	/// </summary>
	/// <returns>The wait strategy timeout custom configuration.</returns>
	[CanBeNull]
	TimeSpan? GetWaitStrategyTimeout();

	/// <summary>
	/// Gets the named pipe connection timeout custom configuration.
	/// </summary>
	/// <returns>The named pipe connection timeout custom configuration.</returns>
	[CanBeNull]
	TimeSpan? GetNamedPipeConnectionTimeout();
}
