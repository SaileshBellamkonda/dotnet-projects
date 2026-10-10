// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabExecResult"/>: required-property round-tripping and the
/// record's structural equality, which <see cref="DeployedContainerLab.ExecAsync"/> relies on when mapping a raw
/// <c>DotNet.Testcontainers.Containers.ExecResult</c> into this library's own shape.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabExecResultTests
{
	/// <summary>Verifies that every required property round-trips the value it was initialized with, including a <see langword="null"/> exit code.</summary>
	[Fact]
	public void New_WithNullExitCode_RoundTripsEveryValue()
	{
		// Arrange / Act
		ContainerLabExecResult result = new() { Stdout = "hello\n", Stderr = string.Empty, ExitCode = null };

		// Assert
		Assert.Equal("hello\n", result.Stdout);
		Assert.Equal(string.Empty, result.Stderr);
		Assert.Null(result.ExitCode);
	}

	/// <summary>Verifies that a non-zero exit code round-trips without this type itself throwing or otherwise reacting to it.</summary>
	[Fact]
	public void New_WithNonZeroExitCode_RoundTripsEveryValue()
	{
		// Arrange / Act
		ContainerLabExecResult result = new() { Stdout = string.Empty, Stderr = "not found\n", ExitCode = 2 };

		// Assert
		Assert.Equal(2, result.ExitCode);
		Assert.Equal("not found\n", result.Stderr);
	}

	/// <summary>Verifies record structural equality for two instances with identical property values.</summary>
	[Fact]
	public void Equals_WithIdenticalPropertyValues_AreEqual()
	{
		// Arrange
		ContainerLabExecResult first = new() { Stdout = "out", Stderr = "err", ExitCode = 0 };
		ContainerLabExecResult second = new() { Stdout = "out", Stderr = "err", ExitCode = 0 };

		// Act / Assert
		Assert.Equal(first, second);
	}

	/// <summary>Verifies record structural equality distinguishes a differing exit code.</summary>
	[Fact]
	public void Equals_WithDifferingExitCode_AreNotEqual()
	{
		// Arrange
		ContainerLabExecResult first = new() { Stdout = "out", Stderr = "err", ExitCode = 0 };
		ContainerLabExecResult second = new() { Stdout = "out", Stderr = "err", ExitCode = 1 };

		// Act / Assert
		Assert.NotEqual(first, second);
	}
}
