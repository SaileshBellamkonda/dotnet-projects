// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exceptions;

/// <summary>
/// Defines the stable error codes that <see cref="ContainerLabException"/> embeds in its <c>[CLAB:&lt;Code&gt;]</c> reason, and classifies which of them a retry can
/// resolve.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors the <c>[NT:&lt;Code&gt;]</c> convention used by NetTiller's own failure taxonomy (<c>GoldBull.NetTiller.Workflow.DeviceErrorCodes</c> and
/// <c>NetTillerFailure</c>): a stable, ASCII-letter code that callers branch on, kept separate from the human-readable message so the message can change without
/// breaking a caller's retry policy. <c>ContainerLab</c> is a foundation project and cannot reference that NetTiller.Workflow type directly (a foundation
/// project references only foundation), so this type is a self-contained mirror of the same convention rather than a shared base.
/// </para>
/// <para>
/// <see cref="INVALID_TOPOLOGY"/> (non-retriable) is raised when <c>containerlab validate</c> rejects the rendered topology, or when
/// <c>ContainerLabEnvironment.ResolveTopologyForDeploy</c> rejects a malformed port entry. <see cref="HELPER_CONTAINER_UNAVAILABLE"/> (retriable) is raised by
/// <c>ContainerLabHelperContainer</c> when the helper container fails its post-start readiness check across every bounded retry attempt.
/// <see cref="DOCKER_DAEMON_UNAVAILABLE"/> (retriable) is raised by <c>ContainerLabOrphanSweeper</c> when the Docker client cannot be created or its first
/// container listing fails. <see cref="COMMAND_FAILED"/> and <see cref="UNKNOWN"/> are raised at several <c>ContainerLabEnvironment</c>/<c>DeployedContainerLab</c>
/// call sites (<c>deploy</c>, <c>destroy</c>, <c>inspect</c>, <c>exec</c>, <c>tools netem set|reset</c>) — see each type's own remarks.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabException"/>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention for error-code taxonomies (see GoldBull.NetTiller.Workflow.DeviceErrorCodes, the convention this type mirrors).")]
public static class ContainerLabErrorCodes
{
	/// <summary>The rendered topology failed <c>containerlab validate</c>: a schema, node, or link error reported by the real, pinned containerlab binary, before anything was created.</summary>
	public const string INVALID_TOPOLOGY = "InvalidTopology";

	/// <summary>The helper container could not be started and verified usable within the configured bounded-retry budget (see <see cref="Runner.ContainerLabHostOptions"/>).</summary>
	public const string HELPER_CONTAINER_UNAVAILABLE = "HelperContainerUnavailable";

	/// <summary>The Docker daemon could not be reached, or returned a transient error, for a reason unrelated to the helper container's own startup sequence.</summary>
	public const string DOCKER_DAEMON_UNAVAILABLE = "DockerDaemonUnavailable";

	/// <summary>A <c>containerlab</c> subcommand other than <c>validate</c> (for example <c>deploy</c>, <c>destroy</c>, or <c>exec</c>) exited with a non-zero status.</summary>
	public const string COMMAND_FAILED = "CommandFailed";

	/// <summary>The failure could not be classified.</summary>
	public const string UNKNOWN = "Unknown";

	private static readonly FrozenSet<string> _all = FrozenSet.ToFrozenSet(
		[INVALID_TOPOLOGY, HELPER_CONTAINER_UNAVAILABLE, DOCKER_DAEMON_UNAVAILABLE, COMMAND_FAILED, UNKNOWN],
		StringComparer.Ordinal);

	// Only INVALID_TOPOLOGY is classified as non-retriable today: it is the only code this layer actually throws for a deterministic (not transient) failure.
	// COMMAND_FAILED is deliberately left unclassified (not in this set) rather than guessed at: deploy/destroy/exec call sites that do not exist yet in this layer
	// are better placed to decide, per failure, whether a given COMMAND_FAILED instance is transient or not.
	private static readonly FrozenSet<string> _nonRetriableCodes = FrozenSet.ToFrozenSet([INVALID_TOPOLOGY], StringComparer.Ordinal);

	/// <summary>
	/// Determines whether <paramref name="code"/> is one of the codes defined by this class.
	/// </summary>
	/// <param name="code">The code to test, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="code"/> is a defined code (ordinal comparison); otherwise, <see langword="false"/>.</returns>
	public static bool IsKnown(string? code) => code is not null && _all.Contains(code);

	/// <summary>
	/// Determines whether a code identifies a failure that a retry cannot fix.
	/// </summary>
	/// <param name="code">The code to classify, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> only for <see cref="INVALID_TOPOLOGY"/>; <see langword="false"/> for <see cref="HELPER_CONTAINER_UNAVAILABLE"/>,
	/// <see cref="DOCKER_DAEMON_UNAVAILABLE"/>, <see cref="COMMAND_FAILED"/>, <see cref="UNKNOWN"/>, <see langword="null"/>, and any code this class does not define.
	/// </returns>
	public static bool IsNonRetriableCode(string? code) => code is not null && _nonRetriableCodes.Contains(code);
}
