// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations;

/// <summary>
/// This class represents the Berth settings.
/// </summary>
[PublicAPI]
public static class BerthSettings
{
	static BerthSettings()
	{
	}

	/// <summary>
	/// Gets or sets the Docker host override value.
	/// </summary>
	[CanBeNull]
	public static string? DockerHostOverride { get; set; }
		= EnvironmentConfiguration.Instance.GetDockerHostOverride() ?? PropertiesFileConfiguration.Instance.GetDockerHostOverride();

	/// <summary>
	/// Gets or sets the Docker socket override value.
	/// </summary>
	[CanBeNull]
	public static string? DockerSocketOverride { get; set; }
		= EnvironmentConfiguration.Instance.GetDockerSocketOverride() ?? PropertiesFileConfiguration.Instance.GetDockerSocketOverride();

	/// <summary>
	/// Gets or sets a value indicating whether the <see cref="ResourceCleanup" /> is enabled or not.
	/// </summary>
	public static bool CleanupEnabled { get; set; }
		= !EnvironmentConfiguration.Instance.GetCleanupDisabled() && !PropertiesFileConfiguration.Instance.GetCleanupDisabled();

	/// <summary>
	/// Gets or sets a prefix that applies to every image that is pulled from Docker Hub.
	/// </summary>
	/// <remarks>
	/// Please verify that all required images exist in your registry.
	/// </remarks>
	[CanBeNull]
	public static string? HubImageNamePrefix { get; set; }
		= EnvironmentConfiguration.Instance.GetHubImageNamePrefix() ?? PropertiesFileConfiguration.Instance.GetHubImageNamePrefix();

	/// <summary>
	/// Gets or sets the wait strategy retry count.
	/// </summary>
	/// <remarks>
	/// This property represents the default value and applies to all wait strategies.
	/// Wait strategies can be configured individually using the wait strategy option callback.
	/// </remarks>
	[CanBeNull]
	public static ushort? WaitStrategyRetries { get; set; }
		= EnvironmentConfiguration.Instance.GetWaitStrategyRetries() ?? PropertiesFileConfiguration.Instance.GetWaitStrategyRetries();

	/// <summary>
	/// Gets or sets the wait strategy interval.
	/// </summary>
	/// <remarks>
	/// This property represents the default value and applies to all wait strategies.
	/// Wait strategies can be configured individually using the wait strategy option callback.
	/// </remarks>
	[CanBeNull]
	public static TimeSpan? WaitStrategyInterval { get; set; }
		= EnvironmentConfiguration.Instance.GetWaitStrategyInterval() ?? PropertiesFileConfiguration.Instance.GetWaitStrategyInterval();

	/// <summary>
	/// Gets or sets the wait strategy timeout.
	/// </summary>
	/// <remarks>
	/// This property represents the default value and applies to all wait strategies.
	/// Wait strategies can be configured individually using the wait strategy option callback.
	/// </remarks>
	[CanBeNull]
	public static TimeSpan? WaitStrategyTimeout { get; set; }
		= EnvironmentConfiguration.Instance.GetWaitStrategyTimeout() ?? PropertiesFileConfiguration.Instance.GetWaitStrategyTimeout();

	/// <summary>
	/// Gets or sets a function that substitutes the image name before an image is pulled.
	/// </summary>
	/// <remarks>
	/// This allows replacing an image name with an alternative on the fly, for example to pull
	/// from a private registry mirror instead of Docker Hub. The substitution runs first; the
	/// Docker Hub image name prefix (see <see cref="HubImageNamePrefix" />) is then applied to
	/// the substituted image, but only if that image does not already specify a registry.
	/// A substitution that sets a registry therefore takes precedence over the prefix.
	/// Return the original image (or <see langword="null" />) to leave it unchanged.
	/// </remarks>
	[CanBeNull]
	public static Func<IImage, IImage>? ImageNameSubstitution { get; set; }

	/// <summary>
	/// Gets or sets the host operating system.
	/// </summary>
	public static IOperatingSystem OS { get; set; }
		= RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? new Windows() : new Unix();

	/// <inheritdoc cref="PortForwardingContainer.ExposeHostPortsAsync" />
	public static Task ExposeHostPortsAsync(ushort port, CancellationToken ct = default)
		=> ExposeHostPortsAsync(new[] { port }, ct);

	/// <inheritdoc cref="PortForwardingContainer.ExposeHostPortsAsync" />
	public static async Task ExposeHostPortsAsync(IEnumerable<ushort> ports, CancellationToken ct = default)
	{
		// Without a runtime there is no instance, and this throws as it did upstream.
		await PortForwardingContainer.Instance!.StartAsync(ct)
			.ConfigureAwait(false);

		await PortForwardingContainer.Instance.ExposeHostPortsAsync(ports, ct)
			.ConfigureAwait(false);
	}
}
