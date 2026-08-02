// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// The per-command entry of a <c>containerlab exec --format json</c> result, keyed by the target node's full
/// container name.
/// </summary>
/// <remarks>
/// <para>
/// SHAPE CONFIRMED against the real pinned <c>ghcr.io/srl-labs/clab:0.79.0</c> image, captured twice (independent
/// Docker-gated runs, identical result both times). The raw wire shape is
/// <c>Dictionary&lt;string, List&lt;ContainerLabExecCommandResult&gt;&gt;</c> — a single-element dictionary keyed by
/// the full <c>clab-&lt;lab&gt;-&lt;node&gt;</c> container name, whose value is a single-element list of this type —
/// for example:
/// <code>
/// {
///   "clab-mylab-n1": [
///     { "cmd": ["echo", "hello"], "return-code": 0, "stdout": "hello\n", "stderr": "" }
///   ]
/// }
/// </code>
/// </para>
/// <para>
/// <see cref="Cmd"/> confirms containerlab splits the <c>--cmd</c> string it was given into argv elements itself
/// (<c>"echo hello"</c> became <c>["echo", "hello"]</c>) and runs it directly, not through a shell — pipes,
/// <c>&amp;&amp;</c>, redirects, and quoted arguments containing spaces do not behave as a caller used to shell
/// semantics might expect; see <see cref="DeployedContainerLab.ExecAsync"/>'s own remarks.
/// </para>
/// <para>
/// <see cref="ReturnCode"/> is marked <see langword="required"/> deliberately: a plain, non-nullable
/// <see langword="int"/> would silently deserialize to <c>0</c> (a false "success") if containerlab ever omits the
/// field, so a missing value instead fails deserialization and surfaces as
/// <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> through <see cref="ContainerLabExecResultParser"/>,
/// rather than being misreported as a successful command.
/// </para>
/// <para>
/// <see cref="Stdout"/> and <see cref="Stderr"/> are read through <see cref="ContainerLabExecTextConverter"/>: containerlab writes a command's output as a JSON
/// number rather than a string when it consists only of a number (observed live: <c>cat /proc/sys/net/ipv4/ip_forward</c> gives <c>"stdout": 0</c>).
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabExecResult"/>
/// <seealso cref="ContainerLabExecJsonContext"/>
/// <seealso cref="ContainerLabExecResultParser"/>
internal sealed record ContainerLabExecCommandResult
{
	/// <summary>Gets the argv containerlab split the <c>--cmd</c> string into and ran directly, with no shell involved.</summary>
	/// <value>The command and its arguments as separate elements, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("cmd")]
	public IReadOnlyList<string>? Cmd { get; init; }

	/// <summary>Gets the target command's own exit status.</summary>
	/// <value>The exit code the command returned inside the node.</value>
	[JsonPropertyName("return-code")]
	public required int ReturnCode { get; init; }

	/// <summary>Gets the target command's own standard output.</summary>
	/// <value>The captured standard output text.</value>
	[JsonPropertyName("stdout")]
	[JsonConverter(typeof(ContainerLabExecTextConverter))]
	public required string Stdout { get; init; }

	/// <summary>Gets the target command's own standard error.</summary>
	/// <value>The captured standard error text.</value>
	[JsonPropertyName("stderr")]
	[JsonConverter(typeof(ContainerLabExecTextConverter))]
	public required string Stderr { get; init; }
}
