// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of how a lab image is resolved (<see cref="ClabImages"/> and <see cref="ClabLabs.ResolveVyosImageAsync(Func{string, string?}, IClabImageStore, CancellationToken)"/>): present locally, pulled, unobtainable (a skip),
/// malformed or failing (a failure). The image store is a fake, so nothing contacts Docker or a registry.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClabImagesTests
{
	/// <summary>Verifies which texts are accepted as image references.</summary>
	/// <param name="reference">The reference.</param>
	/// <param name="valid">Whether it is well formed.</param>
	[Theory]
	[InlineData("alpine", true)]
	[InlineData("alpine:3.20", true)]
	[InlineData("ghcr.io/gold-bull/vyos-stream:latest", true)]
	[InlineData("quay.io/frrouting/frr:containerlab-10.7.1", true)]
	[InlineData("localhost:5000/team/vyos:1", true)]
	[InlineData("lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237", true)]
	[InlineData("ghcr.io/nokia/srlinux@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
	[InlineData("ghcr.io/x/y:v1@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData(" ghcr.io/x/y:1", false)]
	[InlineData("ghcr.io/x/y:1 ", false)]
	[InlineData("ghcr.io/x /y:1", false)]
	[InlineData("ghcr.io/X/Y:1", false)]
	[InlineData("ghcr.io//y:1", false)]
	[InlineData("ghcr.io/x/y:", false)]
	[InlineData(":1", false)]
	[InlineData("-bad/image", false)]
	[InlineData("ghcr.io/x/y:1;rm -rf /", false)]
	[InlineData("ghcr.io/x/y@sha256:short", false)]
	public void IsValidReference_AcceptsWellFormedReferencesOnly(string reference, bool valid)
	{
		// Arrange / Act / Assert
		Assert.Equal(valid, ClabImages.IsValidReference(reference));
	}

	/// <summary>Verifies that a null reference is not valid and that an over-long one is refused.</summary>
	[Fact]
	public void IsValidReference_RejectsNullAndOverlongReferences()
	{
		// Arrange / Act / Assert
		Assert.False(ClabImages.IsValidReference(null));
		Assert.False(ClabImages.IsValidReference("a/" + new string('b', 300)));
	}

	/// <summary>
	/// Verifies what counts as "this image cannot be had here" (a skip): the HTTP statuses 401, 403 and 404 and the registry's own text, including the text captured live for a missing <c>ghcr.io</c> repository
	/// (<c>error from registry: denied</c>); and what does not: no network and registry outages.
	/// </summary>
	/// <param name="statusCode">The HTTP status, when the failure came as one.</param>
	/// <param name="message">The registry's or daemon's text.</param>
	/// <param name="expected">Whether the image is denied or missing.</param>
	[Theory]
	[InlineData(401, "", true)]
	[InlineData(403, "", true)]
	[InlineData(404, "", true)]
	[InlineData(null, "error from registry: denied", true)]
	[InlineData(null, "denied", true)]
	[InlineData(null, "pull access denied for nt-it-missing, repository does not exist or may require 'docker login'", true)]
	[InlineData(null, "unauthorized: authentication required", true)]
	[InlineData(null, "manifest unknown: manifest unknown", true)]
	[InlineData(500, "Get \"https://ghcr.io/v2/\": unauthorized", true)]
	[InlineData(500, "failed to resolve reference \"x\": failed to do request: Head \"https://nonexistent.invalid/v2/foo/manifests/latest\": dial tcp: lookup nonexistent.invalid: no such host", false)]
	[InlineData(500, "net/http: request canceled while waiting for connection", false)]
	[InlineData(503, "service unavailable", false)]
	[InlineData(null, "", false)]
	[InlineData(null, null, false)]
	public void IsDeniedOrMissing_SeparatesAnUnobtainableImageFromABrokenPull(int? statusCode, string? message, bool expected)
	{
		// Arrange / Act / Assert
		Assert.Equal(expected, ClabImages.IsDeniedOrMissing(statusCode, message));
	}

	/// <summary>Verifies that an image already present locally is used as it is: no pull.</summary>
	[Fact]
	public async Task ResolveAsync_WhenThePresentLocally_DoesNotPull()
	{
		// Arrange
		FakeStore store = new() { Present = true };

		// Act
		ClabImageResolution resolution = await ClabImages.ResolveAsync("ghcr.io/x/y:1", store, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(resolution.IsAvailable);
		Assert.False(resolution.WasPulled);
		Assert.Equal("ghcr.io/x/y:1", resolution.Reference);
		Assert.Empty(store.Pulls);
	}

	/// <summary>Verifies that a missing image is pulled and then reported as available and pulled.</summary>
	[Fact]
	public async Task ResolveAsync_WhenMissingAndPullable_Pulls()
	{
		// Arrange
		FakeStore store = new();

		// Act
		ClabImageResolution resolution = await ClabImages.ResolveAsync("ghcr.io/x/y:1", store, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(resolution.IsAvailable);
		Assert.True(resolution.WasPulled);
		Assert.Equal(["ghcr.io/x/y:1"], store.Pulls);
	}

	/// <summary>Verifies that a pull the registry denies or does not know is unavailable (a skip) with the registry's text in the reason, rather than an exception.</summary>
	/// <param name="statusCode">The status of the refused pull.</param>
	/// <param name="detail">The registry's text.</param>
	[Theory]
	[InlineData(null, "error from registry: denied")]
	[InlineData(404, "no such image")]
	[InlineData(401, "")]
	public async Task ResolveAsync_WhenThePullIsDenied_IsUnavailableWithTheReason(int? statusCode, string detail)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(detail);
		FakeStore store = new() { PullFailure = new ClabImagePullException("ghcr.io/x/y:1", statusCode, detail) };

		// Act
		ClabImageResolution resolution = await ClabImages.ResolveAsync("ghcr.io/x/y:1", store, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(resolution.IsAvailable);
		Assert.False(resolution.WasPulled);
		Assert.Contains("ghcr.io/x/y:1", resolution.UnavailableReason, StringComparison.Ordinal);
		Assert.Contains(detail.Trim(), resolution.UnavailableReason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that any other pull error is a failure, not a skip.</summary>
	[Fact]
	public async Task ResolveAsync_WhenThePullFailsOtherwise_Throws()
	{
		// Arrange
		FakeStore store = new() { PullFailure = new ClabImagePullException("ghcr.io/x/y:1", 503, "service unavailable") };

		// Act / Assert
		ClabImagePullException error = await Assert.ThrowsAsync<ClabImagePullException>(() => ClabImages.ResolveAsync("ghcr.io/x/y:1", store, TestContext.Current.CancellationToken));
		Assert.Equal(503, error.StatusCode);
	}

	/// <summary>Verifies that a malformed reference is a failure and that the store is never asked about it.</summary>
	[Fact]
	public async Task ResolveAsync_WithAMalformedReference_ThrowsWithoutAskingTheStore()
	{
		// Arrange
		FakeStore store = new();

		// Act / Assert
		_ = await Assert.ThrowsAsync<ArgumentException>(() => ClabImages.ResolveAsync("not a reference", store, TestContext.Current.CancellationToken));
		Assert.Equal(0, store.Checks);
	}

	/// <summary>Verifies the VyOS image: the default reference without an override, the override when set, and that a blank override means no override.</summary>
	/// <param name="variable">The value of the override variable.</param>
	/// <param name="expected">The reference that is resolved.</param>
	[Theory]
	[InlineData(null, "ghcr.io/gold-bull/vyos-stream:latest")]
	[InlineData("", "ghcr.io/gold-bull/vyos-stream:latest")]
	[InlineData("vyos-stream:test", "vyos-stream:test")]
	[InlineData("registry.example.com/net/vyos:2026.03", "registry.example.com/net/vyos:2026.03")]
	public async Task ResolveVyosImageAsync_UsesTheDefaultUnlessOverridden(string? variable, string expected)
	{
		// Arrange
		FakeStore store = new() { Present = true };

		// Act
		ClabImageResolution resolution = await ClabLabs.ResolveVyosImageAsync(name => name == "NETTILLER_IT_VYOS_IMAGE" ? variable : null, store, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, resolution.Reference);
		Assert.True(resolution.IsAvailable);
	}

	/// <summary>Verifies that a malformed override of the VyOS image is a failure (a typo must not silently skip the VyOS tests), and an unobtainable default is not.</summary>
	[Fact]
	public async Task ResolveVyosImageAsync_WithAMalformedOverride_ThrowsButAnUnobtainableDefaultIsUnavailable()
	{
		// Arrange
		FakeStore denied = new() { PullFailure = new ClabImagePullException(ClabLabs.DEFAULT_VYOS_IMAGE, null, "error from registry: denied") };

		// Act
		ClabImageResolution unavailable = await ClabLabs.ResolveVyosImageAsync(_ => null, denied, TestContext.Current.CancellationToken);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentException>(() => ClabLabs.ResolveVyosImageAsync(_ => "Not A Reference!", new FakeStore(), TestContext.Current.CancellationToken));
		Assert.False(unavailable.IsAvailable);
		Assert.Contains("denied", unavailable.UnavailableReason, StringComparison.Ordinal);
	}

	/// <summary>Verifies the RouterOS image: the pinned default without an override, the override when set, and that a blank override means no override.</summary>
	/// <param name="variable">The value of the override variable.</param>
	/// <param name="expected">The reference that is resolved.</param>
	[Theory]
	[InlineData(null, ClabLabs.DEFAULT_MIKROTIK_IMAGE)]
	[InlineData("", ClabLabs.DEFAULT_MIKROTIK_IMAGE)]
	[InlineData("example.com/routeros:7.99", "example.com/routeros:7.99")]
	public async Task ResolveMikroTikImageAsync_UsesTheDefaultUnlessOverridden(string? variable, string expected)
	{
		// Arrange
		FakeStore store = new() { Present = true };

		// Act
		ClabImageResolution resolution = await ClabLabs.ResolveMikroTikImageAsync(name => name == "NETTILLER_IT_MIKROTIK_IMAGE" ? variable : null, store, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, resolution.Reference);
		Assert.True(resolution.IsAvailable);
	}

	/// <summary>Verifies that the pinned default RouterOS image is a well-formed reference (a digest reference with no tag), so that the resolution does not refuse it.</summary>
	[Fact]
	public void DefaultMikroTikImage_IsAWellFormedDigestReference()
	{
		// Assert
		Assert.True(ClabImages.IsValidReference(ClabLabs.DEFAULT_MIKROTIK_IMAGE));
		Assert.Matches(@"^[a-z0-9./_-]+@sha256:[0-9a-f]{64}$", ClabLabs.DEFAULT_MIKROTIK_IMAGE);
	}

	/// <summary>Verifies that a malformed override of the RouterOS image is a failure (a typo must not silently skip the RouterOS tests), and an unobtainable default is not.</summary>
	[Fact]
	public async Task ResolveMikroTikImageAsync_WithAMalformedOverride_ThrowsButAnUnobtainableDefaultIsUnavailable()
	{
		// Arrange
		FakeStore denied = new() { PullFailure = new ClabImagePullException(ClabLabs.DEFAULT_MIKROTIK_IMAGE, null, "error from registry: denied") };

		// Act
		ClabImageResolution unavailable = await ClabLabs.ResolveMikroTikImageAsync(_ => null, denied, TestContext.Current.CancellationToken);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentException>(() => ClabLabs.ResolveMikroTikImageAsync(_ => "Not A Reference!", new FakeStore(), TestContext.Current.CancellationToken));
		Assert.False(unavailable.IsAvailable);
		Assert.Contains("denied", unavailable.UnavailableReason, StringComparison.Ordinal);
	}

	private sealed class FakeStore : IClabImageStore
	{
		public bool Present { get; init; }

		public ClabImagePullException? PullFailure { get; init; }

		public int Checks { get; private set; }

		public List<string> Pulls { get; } = [];

		public Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken)
		{
			Checks++;
			return Task.FromResult(Present);
		}

		public Task PullAsync(string reference, CancellationToken cancellationToken)
		{
			Pulls.Add(reference);
			return PullFailure is null ? Task.CompletedTask : Task.FromException(PullFailure);
		}
	}
}
