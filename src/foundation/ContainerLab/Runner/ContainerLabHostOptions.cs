// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Configures how <c>ContainerLab</c> starts and drives the containerlab helper container.
/// </summary>
/// <remarks>
/// <para>
/// Bound with the options pattern, mirroring <c>GoldBull.Http.Options.OAuth2ClientOptions</c>: a plain, mutable class with sensible defaults rather than an
/// immutable record, so it can be built up with object-initializer syntax or bound from configuration by a future caller.
/// </para>
/// <para>
/// <see cref="ImageTag"/> defaults to the exact tag the early Docker spike confirmed resolves and works end-to-end against a real Docker daemon
/// (<see cref="DEFAULT_IMAGE_TAG"/>, no <c>v</c> prefix). <see cref="HelperContainerMaxStartAttempts"/> and <see cref="HelperContainerStartRetryDelay"/> tune the
/// bounded-retry-with-backoff startup sequence that the early Docker spike found necessary (not merely defensive): a real race in how Testcontainers applies multiple
/// bind mounts, and the best-effort <c>/etc/hosts</c> fallback, both documented on <c>ContainerLabHelperContainer</c>.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabHelperContainer"/>
public sealed class ContainerLabHostOptions
{
	/// <summary>The containerlab helper image tag the early Docker spike verified resolves and works end-to-end against a real Docker daemon.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
	public const string DEFAULT_IMAGE_TAG = "ghcr.io/srl-labs/clab:0.79.0";

	/// <summary>The default base host path under which every lab's shared workdir is created.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
	public const string DEFAULT_SHARED_WORKDIR_BASE_PATH = "/tmp/goldbull-containerlab/";

	/// <summary>
	/// Gets or sets the containerlab helper container image tag.
	/// </summary>
	/// <value>An image reference including its tag. Defaults to <see cref="DEFAULT_IMAGE_TAG"/>.</value>
	/// <remarks>Overriding this to an unverified tag is the caller's own risk: only <see cref="DEFAULT_IMAGE_TAG"/> has been confirmed end-to-end by this library's own early Docker spike.</remarks>
	public string ImageTag { get; set; } = DEFAULT_IMAGE_TAG;

	/// <summary>
	/// Gets additional bind mounts for the helper container, beyond the mandatory <c>/var/run/docker.sock</c>, <c>/var/run/netns</c>,
	/// <c>/var/lib/docker/containers</c>, the shared workdir, and the best-effort <c>/etc/hosts</c> mounts <see cref="ContainerLabHelperContainer"/> always applies.
	/// </summary>
	/// <value>A list of bind strings in Docker's <c>"&lt;host-path&gt;:&lt;container-path&gt;"</c> format; never <see langword="null"/>, empty by default.</value>
	/// <remarks>
	/// Appended, unvalidated, to the same <c>HostConfig.Binds</c> list the mandatory mounts use (never through the typed <c>WithBindMount</c> fluent method — see
	/// <see cref="ContainerLabHelperContainer"/> for why mixing the two mechanisms is unsafe). A malformed entry surfaces as a Docker daemon error when the
	/// container is created, not as a validation error from this library.
	/// </remarks>
	public IList<string> ExtraBindMounts { get; } = [];

	/// <summary>
	/// Gets additional labels applied to the helper container, beyond the ownership label
	/// (<c>goldbull.containerlab=&lt;resolved-lab-name&gt;</c> — the value is the resolved lab name, not a fixed
	/// <c>"true"</c>) <see cref="ContainerLabHelperContainer"/> always applies.
	/// </summary>
	/// <value>A label-name-to-value map; never <see langword="null"/>, empty by default.</value>
	public IDictionary<string, string> ExtraLabels { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the base host path under which every lab's shared workdir is created.
	/// </summary>
	/// <value>An absolute host path. Defaults to <see cref="DEFAULT_SHARED_WORKDIR_BASE_PATH"/>.</value>
	/// <remarks>
	/// <para>
	/// A lab's workdir below this path is removed recursively when the lab ends, so a deploy or a validation refuses, with an <see cref="ArgumentException"/>, a
	/// value that is not an absolute path below <c>/</c> without <c>.</c>, <c>..</c> or empty segments. One trailing slash is allowed.
	/// </para>
	/// <para>
	/// The per-lab-unique subdirectory under this base path is chosen by the caller that starts a lab (<c>ContainerLabEnvironment.DeployAsync</c>, a later piece
	/// and not part of this layer), not by this options type or by <see cref="ContainerLabHelperContainer"/> itself. The helper creates this base directory on the Docker
	/// host before it bind-mounts it (a missing bind source is not created reliably on every Docker setup, for example Rancher Desktop for WSL2), then creates the
	/// per-lab directory from inside the helper.
	/// </para>
	/// </remarks>
	public string SharedWorkdirBasePath { get; set; } = DEFAULT_SHARED_WORKDIR_BASE_PATH;

	/// <summary>
	/// Gets or sets the maximum number of attempts <see cref="ContainerLabHelperContainer"/> makes to start and verify usable before giving up.
	/// </summary>
	/// <value>A positive attempt count. Defaults to 15. A value less than 1 is treated as 1 by <see cref="ContainerLabHelperContainer"/>.</value>
	/// <remarks>
	/// Required resilience, not speculative hardening. On Rancher Desktop for WSL2, bind-mounting a host path that does not exist turns it into a private
	/// tmpfs and intermittently corrupts the container's other binds, <c>docker.sock</c> included. <see cref="ContainerLabHelperContainer"/> creates every bind
	/// source first, which removed the failures in measurement (32 of 32 helpers good, against 1 to 3 of 8 without it); the budget stays generous as insurance
	/// against the same daemon behaviour on other setups. A failed attempt costs well under a second, and at 50 percent per attempt 15 attempts fail about once
	/// in 32,000 starts.
	/// </remarks>
	public int HelperContainerMaxStartAttempts { get; set; } = 15;

	/// <summary>
	/// Gets or sets the delay between helper container startup attempts.
	/// </summary>
	/// <value>A non-negative delay. Defaults to 300 milliseconds.</value>
	public TimeSpan HelperContainerStartRetryDelay { get; set; } = TimeSpan.FromMilliseconds(300);
}
