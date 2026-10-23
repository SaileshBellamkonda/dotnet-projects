// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.ContainerLab;

/// <summary>
/// Docker-free unit tests of <see cref="NetTillerContainerLabExtensions"/>'s node-endpoint-to-<see cref="NetTillerOptions"/> mapping.
/// </summary>
/// <remarks>
/// <see cref="DeployedContainerLab"/>'s constructor is internal (built only via <c>ContainerLabEnvironment.DeployAsync</c>, which needs
/// Docker), so these tests exercise the pure mapping through the internal
/// <see cref="NetTillerContainerLabExtensions.ResolveNetTillerOptions(ContainerLabNodeEndpoint)"/> helper directly, against a
/// <see cref="ContainerLabNodeEndpoint"/> constructed in isolation, plus the one argument check on the public extension method that
/// does not require a real deployed lab.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerContainerLabExtensionsTests
{
	/// <summary>Verifies that the resolved endpoint's host and port are copied onto the returned options.</summary>
	[Theory]
	[InlineData("127.0.0.1", 2222)]
	[InlineData("containerlab-helper", 50000)]
	public void ResolveNetTillerOptions_WithEndpoint_MapsHostAndPort(string host, int port)
	{
		// Arrange
		ContainerLabNodeEndpoint endpoint = new() { Host = host, Port = port };

		// Act
		NetTillerOptions options = NetTillerContainerLabExtensions.ResolveNetTillerOptions(endpoint);

		// Assert
		Assert.Equal(host, options.Host);
		Assert.Equal(port, options.Port);
	}

	/// <summary>Verifies that every other option is left at its default, rather than speculatively populated.</summary>
	[Fact]
	public void ResolveNetTillerOptions_WithEndpoint_LeavesOtherOptionsAtDefault()
	{
		// Arrange
		ContainerLabNodeEndpoint endpoint = new() { Host = "127.0.0.1", Port = 2222 };
		NetTillerOptions defaults = new();

		// Act
		NetTillerOptions options = NetTillerContainerLabExtensions.ResolveNetTillerOptions(endpoint);

		// Assert
		Assert.Null(options.Username);
		Assert.Null(options.Password);
		Assert.Null(options.DeviceType);
		Assert.Equal(defaults.ConnectionTimeout, options.ConnectionTimeout);
	}

	/// <summary>Verifies that a <see langword="null"/> endpoint is rejected rather than mapped to a blank options instance.</summary>
	[Fact]
	public void ResolveNetTillerOptions_WithNullEndpoint_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerContainerLabExtensions.ResolveNetTillerOptions(null!));

	/// <summary>Verifies that the public extension method rejects a <see langword="null"/> deployed lab before resolving anything.</summary>
	[Fact]
	public void ToNetTillerOptions_WithNullDeployedContainerLab_Throws()
	{
		// Arrange
		DeployedContainerLab deployedContainerLab = null!;

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() => deployedContainerLab.ToNetTillerOptions("node1", 2222));
	}
}
