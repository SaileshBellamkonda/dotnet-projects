// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.Architecture;

/// <summary>
/// The "no bind mounts" rule of the live tier: a lab that NetTiller code or a NetTiller test deploys has no bind mount of its own.
/// </summary>
/// <remarks>
/// <para>
/// A bind mount needs a source that exists on the Docker host, and on a Docker setup that runs in a VM (the Rancher Desktop for
/// WSL2 setup of this repository's lab) a missing source turns the mount into a private tmpfs, intermittently, and the damage
/// spreads to the other binds of the same container. The <c>ContainerLab</c> library handles that for the binds of its own helper
/// container; the labs of the live tier publish a Docker-assigned port and nothing else, so a bind mount in NetTiller code or tests
/// would bring that flakiness back.
/// </para>
/// <para>
/// The rule bans the members that add a bind: <c>ContainerLabHostOptions.ExtraBindMounts</c> (the options of the helper
/// container), the typed <c>WithBindMount</c>, <c>WithVolumeMount</c>, <c>WithMount</c> and <c>WithTmpfsMount</c> methods of the
/// container builder, and the <c>Binds</c> list of a Docker host configuration, plus any member called <c>BindMounts</c>. It reads
/// identifiers of C# code only (comments and string literals are not code), in every C# file below <see cref="Scope"/>. The
/// <c>ContainerLab</c> library below <c>src/foundation</c> and its own tests are not scanned: the library owns its mounts. Not
/// covered because no identifier shows it: a bind written as a command-line argument or as text of a topology file.
/// </para>
/// </remarks>
internal static class LabBindMountRules
{
	/// <summary>
	/// The name of the rule, shown in findings.
	/// </summary>
	public const string RULE = "lab-bind-mount";

	/// <summary>
	/// The folders that the rule scans, each covering everything below it: the NetTiller sources and the NetTiller tests.
	/// </summary>
	public static readonly ImmutableArray<string> Scope = ["src/nettiller", "test/nettiller"];

	/// <summary>
	/// The identifiers that add a bind mount (or a tmpfs or volume mount) to a lab container.
	/// </summary>
	private static readonly FrozenSet<string> _bannedMembers =
		FrozenSet.Create(StringComparer.Ordinal, "ExtraBindMounts", "BindMounts", "WithBindMount", "WithVolumeMount", "WithMount", "WithTmpfsMount", "Binds");

	/// <summary>
	/// Finds every identifier in a file that adds a bind mount.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per identifier, in source order; empty when the file adds no bind.</returns>
	public static IReadOnlyList<SourceViolation> ScanSource(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		return
		[
			.. file.Tree.GetRoot().DescendantTokens()
				.Where(static token => token.IsKind(SyntaxKind.IdentifierToken) && _bannedMembers.Contains(token.ValueText))
				.Select(token => new SourceViolation(
					file.RelativePath,
					token.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
					RULE,
					$"'{token.ValueText}' adds a bind mount to a lab; the labs of the live tier publish a Docker-assigned port and mount nothing.")),
		];
	}
}
