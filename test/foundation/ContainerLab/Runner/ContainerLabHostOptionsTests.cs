// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabHostOptions"/>'s defaults.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabHostOptionsTests
{
	/// <summary>Verifies that a new instance defaults to the spike-confirmed image tag, with no "v" prefix.</summary>
	[Fact]
	public void New_DefaultImageTag_IsThePhase0VerifiedTagWithNoVPrefix()
	{
		// Arrange / Act
		ContainerLabHostOptions options = new();

		// Assert
		Assert.Equal("ghcr.io/srl-labs/clab:0.79.0", options.ImageTag);
		Assert.Equal(ContainerLabHostOptions.DEFAULT_IMAGE_TAG, options.ImageTag);
	}

	/// <summary>Verifies that a new instance defaults to empty extra-mounts and extra-labels collections.</summary>
	[Fact]
	public void New_ExtraBindMountsAndExtraLabels_DefaultToEmpty()
	{
		// Arrange / Act
		ContainerLabHostOptions options = new();

		// Assert
		Assert.Empty(options.ExtraBindMounts);
		Assert.Empty(options.ExtraLabels);
	}

	/// <summary>Verifies that a new instance defaults to a positive, bounded startup retry budget.</summary>
	[Fact]
	public void New_HelperContainerStartupTuning_DefaultsToABoundedRetryBudget()
	{
		// Arrange / Act
		ContainerLabHostOptions options = new();

		// Assert
		Assert.Equal(15, options.HelperContainerMaxStartAttempts);
		Assert.Equal(TimeSpan.FromMilliseconds(300), options.HelperContainerStartRetryDelay);
	}

	/// <summary>Verifies that a new instance defaults the shared workdir base path to the documented placeholder path.</summary>
	[Fact]
	public void New_SharedWorkdirBasePath_DefaultsToTheDocumentedPath()
	{
		// Arrange / Act
		ContainerLabHostOptions options = new();

		// Assert
		Assert.Equal("/tmp/goldbull-containerlab/", options.SharedWorkdirBasePath);
	}

	/// <summary>Verifies that a base path that could make the workdir removal reach outside one lab directory is refused.</summary>
	/// <param name="basePath">The configured base path.</param>
	[Theory]
	[InlineData("")]
	[InlineData("tmp/labs")]
	[InlineData("./labs")]
	[InlineData("/")]
	[InlineData("//")]
	[InlineData("/tmp/../etc")]
	[InlineData("/tmp/./labs")]
	[InlineData("/tmp//labs")]
	[InlineData("//tmp/labs")]
	[InlineData("/tmp/labs//")]
	public void BuildSharedWorkdirHostPath_WithAnUnsafeBasePath_Throws(string basePath)
	{
		// Arrange
		ContainerLabHostOptions options = new() { SharedWorkdirBasePath = basePath };

		// Act / Assert
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ContainerLabEnvironment.BuildSharedWorkdirHostPath(options, "lab-1"));
		Assert.Contains(nameof(ContainerLabHostOptions.SharedWorkdirBasePath), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an absolute base path gives the lab its own directory below it, with or without a trailing slash.</summary>
	/// <param name="basePath">The configured base path.</param>
	/// <param name="expected">The directory of the lab.</param>
	[Theory]
	[InlineData(ContainerLabHostOptions.DEFAULT_SHARED_WORKDIR_BASE_PATH, "/tmp/goldbull-containerlab/lab-1")]
	[InlineData("/srv/labs", "/srv/labs/lab-1")]
	[InlineData("/labs", "/labs/lab-1")]
	[InlineData("/tmp/..labs/.cache", "/tmp/..labs/.cache/lab-1")]
	public void BuildSharedWorkdirHostPath_WithAnAbsoluteBasePath_AppendsTheLabName(string basePath, string expected)
	{
		// Arrange
		ContainerLabHostOptions options = new() { SharedWorkdirBasePath = basePath };

		// Act / Assert
		Assert.Equal(expected, ContainerLabEnvironment.BuildSharedWorkdirHostPath(options, "lab-1"));
	}

	/// <summary>Verifies that a lab name that would add path segments is refused.</summary>
	[Fact]
	public void BuildSharedWorkdirHostPath_WithASlashInTheLabName_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentException>(() => ContainerLabEnvironment.BuildSharedWorkdirHostPath(new ContainerLabHostOptions(), "../../etc-1"));

	/// <summary>Verifies that a deploy and a validation refuse an unsafe base path before they reach Docker.</summary>
	[Fact]
	public async Task DeployAsyncAndValidateAsync_WithAnUnsafeBasePath_ThrowBeforeReachingDocker()
	{
		// Arrange
		ContainerLabHostOptions options = new() { SharedWorkdirBasePath = "relative" };
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab").AddNode("n1", image: "alpine:3.20").Build();

		// Act / Assert
		await Assert.ThrowsAsync<ArgumentException>(() => ContainerLabEnvironment.DeployAsync(topology, options, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentException>(() => ContainerLabEnvironment.ValidateAsync(topology, options, TestContext.Current.CancellationToken));
	}

}
