// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Docker-free unit tests of the shared-workdir path helpers on <see cref="ContainerLabHelperContainer"/>: which directory the helper bind-mounts and which
/// existing ancestor a bootstrap container binds to create it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabHelperContainerWorkdirPathTests
{
	/// <summary>Verifies that the workdir parent is the path without its last segment.</summary>
	[Theory]
	[InlineData("/tmp/goldbull-containerlab/lab1-abcd1234", "/tmp/goldbull-containerlab")]
	[InlineData("/tmp/goldbull-containerlab/lab1-abcd1234/", "/tmp/goldbull-containerlab")]
	[InlineData("/var/lib/x/y/z", "/var/lib/x/y")]
	[InlineData("/tmp/lab", "/tmp")]
	public void GetWorkdirParent_ReturnsThePathWithoutItsLastSegment(string path, string expected)
	{
		// Act
		string parent = ContainerLabHelperContainer.GetWorkdirParent(path);

		// Assert
		Assert.Equal(expected, parent);
	}

	/// <summary>Verifies that a path directly under the root keeps itself as its own bind root instead of becoming empty.</summary>
	[Fact]
	public void GetWorkdirParent_WithASingleSegmentPath_ReturnsThePathItself()
	{
		// Act
		string parent = ContainerLabHelperContainer.GetWorkdirParent("/lab");

		// Assert
		Assert.Equal("/lab", parent);
	}

	/// <summary>Verifies that the top-level directory is the first path segment.</summary>
	[Theory]
	[InlineData("/tmp/goldbull-containerlab", "/tmp")]
	[InlineData("/tmp", "/tmp")]
	[InlineData("/var/lib/goldbull/labs/", "/var")]
	public void GetTopLevelDirectory_ReturnsTheFirstPathSegment(string path, string expected)
	{
		// Act
		string top = ContainerLabHelperContainer.GetTopLevelDirectory(path);

		// Assert
		Assert.Equal(expected, top);
	}

	/// <summary>Verifies that a blank path is rejected.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void GetWorkdirParent_WithABlankPath_Throws(string path)
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(() => ContainerLabHelperContainer.GetWorkdirParent(path));
		Assert.Throws<ArgumentException>(() => ContainerLabHelperContainer.GetTopLevelDirectory(path));
	}
}
