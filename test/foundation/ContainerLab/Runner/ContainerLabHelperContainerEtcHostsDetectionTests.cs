// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabHelperContainer.IsEtcHostsBindFailure(Exception?)"/>: the pure text-matching logic factored out of the
/// helper container's best-effort <c>/etc/hosts</c> bind-mount fallback, exercised without Docker or a real container. The rest of
/// <see cref="ContainerLabHelperContainer"/> needs Docker and is intentionally not tested here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabHelperContainerEtcHostsDetectionTests
{
	/// <summary>Verifies that the exact error text an early spike captured is recognized as the known <c>/etc/hosts</c> single-file-bind failure.</summary>
	[Fact]
	public void IsEtcHostsBindFailure_WithTheKnownFailureText_ReturnsTrue()
	{
		// Arrange
		InvalidOperationException exception = new("error mounting \"/var/lib/docker/docker-mounts/abc123\" to rootfs at \"/etc/hosts\": not a directory");

		// Act
		bool result = ContainerLabHelperContainer.IsEtcHostsBindFailure(exception);

		// Assert
		Assert.True(result);
	}

	/// <summary>
	/// Verifies that the known failure text is still recognized when it arrives JSON-escaped, the shape <c>Docker.DotNet</c>'s own <c>DockerApiException</c>
	/// actually carries (the raw HTTP response body, where the quotes around <c>/etc/hosts</c> are backslash-escaped) rather than the plain, unescaped form a
	/// `docker` CLI error would show.
	/// </summary>
	[Fact]
	public void IsEtcHostsBindFailure_WithJsonEscapedDockerApiExceptionShapedText_ReturnsTrue()
	{
		// Arrange
		InvalidOperationException exception = new(
			"Docker API responded with status code=InternalServerError, response={\"message\":\"failed to create task for container: "
			+ "failed to create shim task: OCI runtime create failed: runc create failed: unable to start container process: error mounting "
			+ "\\\"/var/lib/docker/docker-mounts/abc123\\\" to rootfs at \\\"/etc/hosts\\\": not a directory: unknown\"}");

		// Act
		bool result = ContainerLabHelperContainer.IsEtcHostsBindFailure(exception);

		// Assert
		Assert.True(result);
	}

	/// <summary>Verifies that the marker is found when it is carried by an inner exception rather than the outer one.</summary>
	[Fact]
	public void IsEtcHostsBindFailure_WithMarkerOnInnerException_ReturnsTrue()
	{
		// Arrange
		InvalidOperationException inner = new("to rootfs at \"/etc/hosts\": not a directory");
		InvalidOperationException outer = new("container creation failed", inner);

		// Act
		bool result = ContainerLabHelperContainer.IsEtcHostsBindFailure(outer);

		// Assert
		Assert.True(result);
	}

	/// <summary>Verifies that an unrelated failure is not mistaken for the known <c>/etc/hosts</c> shape.</summary>
	[Fact]
	public void IsEtcHostsBindFailure_WithUnrelatedFailure_ReturnsFalse()
	{
		// Arrange
		InvalidOperationException exception = new("pull access denied for ghcr.io/srl-labs/clab, repository does not exist or may require authorization");

		// Act
		bool result = ContainerLabHelperContainer.IsEtcHostsBindFailure(exception);

		// Assert
		Assert.False(result);
	}

	/// <summary>Verifies that a <see langword="null"/> exception is handled without throwing.</summary>
	[Fact]
	public void IsEtcHostsBindFailure_WithNull_ReturnsFalse()
	{
		// Arrange / Act
		bool result = ContainerLabHelperContainer.IsEtcHostsBindFailure(null);

		// Assert
		Assert.False(result);
	}
}
