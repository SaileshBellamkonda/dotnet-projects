// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Netem;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabNetemOptions"/>: default values and the record's structural
/// equality, which <see cref="DeployedContainerLab.SetNetemAsync"/> relies on to destructure the options into
/// <see cref="Runner.ContainerLabArgumentBuilder.BuildNetemSet"/>'s own already-tested parameters.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabNetemOptionsTests
{
	/// <summary>Verifies that every property defaults to <see langword="null"/> when not set, matching <see cref="Runner.ContainerLabArgumentBuilder.BuildNetemSet"/>'s own all-optional parameters.</summary>
	[Fact]
	public void New_WithNoPropertiesSet_EveryPropertyIsNull()
	{
		// Arrange / Act
		ContainerLabNetemOptions options = new();

		// Assert
		Assert.Null(options.Delay);
		Assert.Null(options.Jitter);
		Assert.Null(options.Loss);
		Assert.Null(options.Rate);
		Assert.Null(options.Corruption);
	}

	/// <summary>Verifies that every property round-trips the value it was initialized with.</summary>
	[Fact]
	public void New_WithEveryPropertySet_RoundTripsEveryValue()
	{
		// Arrange / Act
		ContainerLabNetemOptions options = new()
		{
			Delay = "100ms",
			Jitter = "10ms",
			Loss = 5.5,
			Rate = "1000kbit",
			Corruption = 0.5,
		};

		// Assert
		Assert.Equal("100ms", options.Delay);
		Assert.Equal("10ms", options.Jitter);
		Assert.Equal(5.5, options.Loss);
		Assert.Equal("1000kbit", options.Rate);
		Assert.Equal(0.5, options.Corruption);
	}

	/// <summary>Verifies record structural equality for two instances with identical property values.</summary>
	[Fact]
	public void Equals_WithIdenticalPropertyValues_AreEqual()
	{
		// Arrange
		ContainerLabNetemOptions first = new() { Delay = "100ms", Loss = 5.5 };
		ContainerLabNetemOptions second = new() { Delay = "100ms", Loss = 5.5 };

		// Act / Assert
		Assert.Equal(first, second);
	}

	/// <summary>Verifies record structural equality distinguishes a differing property value.</summary>
	[Fact]
	public void Equals_WithDifferingPropertyValue_AreNotEqual()
	{
		// Arrange
		ContainerLabNetemOptions first = new() { Delay = "100ms" };
		ContainerLabNetemOptions second = new() { Delay = "200ms" };

		// Act / Assert
		Assert.NotEqual(first, second);
	}
}
