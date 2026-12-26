#nullable enable

using System;

namespace GoldBull.Berth.Configurations;

/// <summary>
/// The properties file configuration, with the <c>tc.host</c> property as the Docker host.
/// </summary>
internal sealed class TestcontainersHostConfiguration : PropertiesFileConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="TestcontainersHostConfiguration"/> class that reads the properties file.
	/// </summary>
	public TestcontainersHostConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TestcontainersHostConfiguration"/> class.
	/// </summary>
	/// <param name="lines">The lines of a properties file.</param>
	public TestcontainersHostConfiguration(params string[] lines)
		: base(lines)
	{
	}

	/// <inheritdoc/>
	protected override Uri? GetDockerHost(string propertyName) => base.GetDockerHost("tc.host");

	/// <inheritdoc/>
	protected override string? GetDockerHostOverride(string propertyName) => null; // A tc.host engine takes no override.

	/// <inheritdoc/>
	protected override string? GetDockerSocketOverride(string propertyName) => null;
}
