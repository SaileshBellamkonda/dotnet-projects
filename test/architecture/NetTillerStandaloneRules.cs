// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// One <c>ProjectReference</c>, <c>PackageReference</c> or <c>GlobalPackageReference</c> item declared in a shared build
/// file, together with the <c>Condition</c> of the item and of every element that encloses it.
/// </summary>
/// <param name="IsProject"><see langword="true"/> for a <c>ProjectReference</c>; <see langword="false"/> for a package.</param>
/// <param name="Include">The project name (for a project) or package id (for a package).</param>
/// <param name="Conditions">The <c>Condition</c> attributes of the item and its ancestors; every one must hold.</param>
internal sealed record CentralItem(bool IsProject, string Include, ImmutableArray<string> Conditions);

/// <summary>
/// The rules and file readers behind <see cref="NetTillerStandaloneRuleTests"/>: proof that <c>NetTiller.Core</c>,
/// <c>NetTiller.Templates.TextExtract</c> (with the engine <c>TextExtract</c> behind it) work in any DI, Generic Host or ASP.NET application and never
/// need the workflow engine.
/// </summary>
/// <remarks>
/// <para>
/// The product-first dependency rules in <see cref="ProductArchitectureRuleTests"/> allow this, because the workflow
/// product's engine types (<c>[Step]</c>/<c>[Workflow]</c>, <c>WorkflowRunContext</c>, the worker-builder extensions)
/// are exactly what the nettiller product's own <c>NetTiller.Workflow*</c> siblings need, and those siblings are named
/// in <c>ProductArchitectureRuleTests</c>' sanctioned cross-product exceptions. Nothing in that layering guarantees
/// the standalone trio never grows the same reference: a stray <c>ProjectReference</c> from <c>NetTiller</c> itself to
/// the workflow product would pass every product-boundary rule (nettiller -> workflow is a real cross-product edge,
/// but that rule only forbids <em>unsanctioned</em> ones, and this exact edge exists for the sanctioned siblings).
/// These rules close that gap by naming the standalone trio explicitly, rather than trusting that no future sibling
/// project happens to reference the workflow engine on their behalf:
/// </para>
/// <list type="bullet">
/// <item>the transitive project closure of every standalone NetTiller project holds no workflow-product project;</item>
/// <item>no project in that closure (and no shared build file) declares a package whose id names the workflow product;</item>
/// <item>the engine <c>TextExtract</c> behind the template package declares no package at all and knows nothing of <c>NetTiller</c>;</item>
/// <item>no project in the closure references ASP.NET Core or the concrete generic host, only the DI/Options/Logging abstractions;</item>
/// <item>the standalone integration test project (<c>test/nettiller/Integration/Standalone</c>, which proves this by hosting a real ASP.NET Core application and a Generic Host
/// worker) references only <c>NetTiller</c> and <c>NetTiller.Templates.TextExtract</c> and passes the forbidden-project and forbidden-package rules; it legitimately references
/// the ASP.NET Core shared framework, the FxSsh package (a test dependency pin) and the Testcontainers package (a runtime dependency pin), which the shared test library and the integration projects use, so the web-host rule (d) does not apply to it;</item>
/// <item>the use-case profiles package <c>NetTiller.Profiles</c> is one of the standalone projects: it references only <c>NetTiller.Core</c> and declares no package (rule (h)), and the
/// bodies of the workflow and Durable Task layers (every <c>NetTiller</c> project with a <c>Workflow</c> or <c>DTFx</c> name segment that is not a step or an activity layer and not the step layer or the activity layer of a protocol pack:
/// <c>NetTiller.Workflow[.Abstractions]</c>, <c>NetTiller.DTFx[.Abstractions]</c> and the same layers of every pack, the contracts and bodies of a protocol pack included) reach neither it, nor the core, nor any pack, nor a step or an activity
/// layer (rule (i)); the step layer and the activity layer of a protocol pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>, <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>) are governed by rule (g) instead.</item>
/// </list>
/// <para>
/// The rules read what project files <em>declare</em>. They cannot see the dependencies a NuGet package brings with it;
/// that half of the guarantee is covered by <c>dotnet list package --include-transitive</c>, by
/// <c>obj/project.assets.json</c> and by the nuspec of the packed projects. Centrally injected items are treated as
/// present in every project regardless of their <c>Condition</c>, which is deliberately conservative.
/// </para>
/// </remarks>
internal static partial class NetTillerStandaloneRules
{
	private const string ProjectReferenceElement = "ProjectReference";
	private const string PackageReferenceElement = "PackageReference";
	private const string GlobalPackageReferenceElement = "GlobalPackageReference";
	private const string FrameworkReferenceElement = "FrameworkReference";
	private const string SolutionDirToken = "$(SolutionDir)";

	private static readonly ImmutableArray<string> ForbiddenPackageMarkers = ["GoldBull.Workflow", "DurableTask", "LLL.", "GoldBull.DTFx"];

	private const string NETTILLER_SOURCE_ROOT = "src/nettiller";

	// NetTiller, Protocol and at least one segment of the protocol name come before the engine segment of a protocol-pack layer.
	private const int MIN_SEGMENTS_BEFORE_ENGINE = 3;

	private static readonly ImmutableArray<string> EngineSegments = ["Workflow", "DTFx"];

	private static readonly Lazy<ImmutableArray<string>> _netTillerProjects =
		new(static () => DeriveNetTillerProjects(RepositoryFiles.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot, NETTILLER_SOURCE_ROOT)));

	private static readonly ImmutableArray<string> WebHostSdks =
	[
		"Microsoft.NET.Sdk.Web",
		"Microsoft.NET.Sdk.Razor",
		"Microsoft.NET.Sdk.BlazorWebAssembly",
		"Microsoft.NET.Sdk.Worker",
	];

	/// <summary>
	/// Gets the standalone NetTiller projects: every project file under <c>src/nettiller</c> except those below a <c>Workflow</c> or <c>DTFx</c> folder or with a <c>Workflow</c> or <c>DTFx</c> name segment, derived from the tracked files.
	/// </summary>
	/// <value>The project names without their extension, in ordinal order.</value>
	/// <remarks>
	/// Derived rather than listed, so a package added under <c>src/nettiller</c> is held to the standalone rules without anyone editing a list.
	/// </remarks>
	public static ImmutableArray<string> NetTillerProjects => _netTillerProjects.Value;

	/// <summary>
	/// Derives the standalone NetTiller project names from repository-relative file paths.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths (forward slashes) to look at; only project files below <c>src/nettiller</c> count.</param>
	/// <returns>The project names without their extension, in ordinal order, without duplicates.</returns>
	/// <remarks>
	/// The rule is by project file, not by folder: a folder that holds only build output is not a project. A project with a <c>Workflow</c> or <c>DTFx</c> folder
	/// segment, or a name segment, belongs to an engine-facing layer, which legitimately references the engine, and is excluded. A segment is a whole dot-separated part
	/// of the name, so <c>NetTiller.Workflowish</c> is a standalone project. <see cref="FindEngineFolderMismatches"/> proves that folder and name agree.
	/// </remarks>
	public static ImmutableArray<string> DeriveNetTillerProjects(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return
		[
			.. trackedPaths
				.Select(static path => path.Replace('\\', '/'))
				.Where(static path => path.StartsWith(NETTILLER_SOURCE_ROOT + "/", StringComparison.Ordinal) && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
				.Where(static path => !path.Split('/')[..^1].Any(static segment => EngineSegments.Contains(segment, StringComparer.Ordinal)))
				.Select(static path => Path.GetFileNameWithoutExtension(path))
				.Where(static name => !HasEngineSegment(name))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Determines whether a project is one of the standalone NetTiller projects.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a name in <see cref="NetTillerProjects"/>.</returns>
	/// <remarks>
	/// Exact names, not a <c>NetTiller.</c> prefix match: the nettiller product's own workflow siblings (<c>NetTiller.Workflow</c>,
	/// <c>NetTiller.Workflow.Abstractions</c>, <c>NetTiller.Workflow.Steps</c>) also start with <c>NetTiller.</c> and legitimately
	/// reference the workflow engine — they are not part of the standalone set these rules protect.
	/// </remarks>
	public static bool IsNetTillerProject(string projectName) => NetTillerProjects.Contains(projectName, StringComparer.Ordinal);

	/// <summary>
	/// Determines whether a project has a <c>Workflow</c> or <c>DTFx</c> segment in its name.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> when a whole dot-separated part of the name is <c>Workflow</c> or <c>DTFx</c>.</returns>
	public static bool HasEngineSegment(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return projectName.Split('.').Any(static segment => EngineSegments.Contains(segment, StringComparer.Ordinal));
	}

	/// <summary>
	/// Determines whether a project is a wire-protocol plugin package of NetTiller (<c>NetTiller.Protocol.*</c>), which implements a transport for
	/// <c>NetTiller.Core</c> and which neither <c>NetTiller.Core*</c> nor another protocol package may reach.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for <c>NetTiller.Protocol.*</c> projects without a <c>Workflow</c> or <c>DTFx</c> name segment: the engine layers of a protocol pack
	/// (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>) are engine-facing projects, not protocol packages.
	/// </returns>
	public static bool IsProtocolProject(string projectName) =>
		projectName.StartsWith("NetTiller.Protocol.", StringComparison.Ordinal) && !HasEngineSegment(projectName);

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of a protocol pack: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> or <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> when the name starts with <c>NetTiller.Protocol.</c>, holds at least one segment for the protocol before its first engine segment, and ends in that engine segment followed by its layer exactly
	/// (<c>Workflow.Steps</c>, <c>DTFx.Activities</c>); the match is on whole segments of the exact case, so <c>NetTiller.Protocol.&lt;X&gt;.Workflowish</c>, <c>NetTiller.Protocol.Workflow.Steps</c>, a layer of the other engine
	/// (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Activities</c>) and the contracts and bodies of the pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow</c>, <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Abstractions</c>) do not count.
	/// </returns>
	/// <remarks>
	/// Rule (g) governs such a project (it may reference the protocol package of its own pack and no other protocol package), so rule (i) does not take it for a body. Every other protocol-pack project with an engine segment is a body:
	/// its contracts and its bodies reach neither the core, nor the protocol package, nor a step layer. The pairing reads <c>NetTiller.Protocol.&lt;X&gt;.&lt;Engine&gt;.&lt;Layer&gt;</c>; the layer of an engine is its step layer
	/// (<c>Workflow</c>) or its activity layer (<c>DTFx</c>), the stricter of the readings that text allows.
	/// </remarks>
	public static bool IsProtocolPackSatellite(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return ProtocolPackageOf(projectName) is not null;
	}

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of the pack that a protocol package is the core of: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> or
	/// <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c> for the protocol package <c>NetTiller.Protocol.&lt;X&gt;</c>.
	/// </summary>
	/// <param name="referrerName">The name of the project that declares the reference.</param>
	/// <param name="protocolName">The name of the referenced protocol package.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="referrerName"/> is a layer in the sense of <see cref="IsProtocolPackSatellite"/> and <paramref name="protocolName"/> is its name up to its first engine segment; the match is on whole
	/// segments, so a package whose name only starts like the pack does not count, and the contracts and bodies of the pack are paired with nothing.
	/// </returns>
	public static bool IsPairedProtocolSatellite(string referrerName, string protocolName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(referrerName);
		ArgumentException.ThrowIfNullOrWhiteSpace(protocolName);

		return string.Equals(ProtocolPackageOf(referrerName), protocolName, StringComparison.Ordinal);
	}

	/// <summary>
	/// Determines whether a project must never be reachable from the standalone NetTiller trio: any project belonging
	/// to the workflow product or to the dtfx product.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for <c>Workflow</c> and every <c>Workflow.*</c> project, and for <c>DTFx</c>, <c>DTFx.*</c> and any
	/// project with a <c>.DTFx</c> segment (<c>NetTiller.DTFx</c>, <c>ServiceNow.DTFx.Abstractions</c>, ...).
	/// </returns>
	/// <remarks>
	/// Matching is by name, not by looking up the project's <see cref="ProjectNode.Product"/> in the graph: this
	/// predicate also runs over names discovered only through a central injection, which never resolves to a real
	/// <see cref="ProjectNode"/>. By this repository's product-first naming convention, a project's name is prefixed
	/// with its product's name, so <c>Workflow</c>/<c>Workflow.*</c> reliably identifies the workflow product itself —
	/// it does not match the nettiller product's own <c>NetTiller.Workflow*</c> siblings, which start with <c>NetTiller.</c>.
	/// The Durable Task Framework layers of other products are caught by their <c>.DTFx</c> segment instead
	/// (<c>NetTiller.DTFx</c>, <c>NetTiller.DTFx.Activities</c>, <c>ServiceNow.DTFx</c>).
	/// </remarks>
	public static bool IsForbiddenProject(string projectName) =>
		string.Equals(projectName, "Workflow", StringComparison.Ordinal)
		|| projectName.StartsWith("Workflow.", StringComparison.Ordinal)
		|| string.Equals(projectName, "DTFx", StringComparison.Ordinal)
		|| projectName.StartsWith("DTFx.", StringComparison.Ordinal)
		|| projectName.EndsWith(".DTFx", StringComparison.Ordinal)
		|| projectName.Contains(".DTFx.", StringComparison.Ordinal);

	/// <summary>
	/// Determines whether a package id names the workflow engine, the Durable Task stack (<c>DurableTask</c> or the
	/// <c>LLL.</c> packages) or a GoldBull package wrapping either.
	/// </summary>
	/// <param name="packageId">The package id.</param>
	/// <returns><see langword="true"/> when the id contains one of the forbidden markers, ignoring case.</returns>
	public static bool IsForbiddenPackage(string packageId) =>
		ForbiddenPackageMarkers.Any(marker => packageId.Contains(marker, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// Determines whether a package (or framework) id drags ASP.NET Core or the concrete generic host into a library.
	/// The hosting <em>abstractions</em> and the DI abstractions are fine; they run in every host.
	/// </summary>
	/// <param name="packageId">The package or framework id.</param>
	/// <returns><see langword="true"/> for <c>Microsoft.AspNetCore.*</c> and non-abstractions <c>Microsoft.Extensions.Hosting*</c>.</returns>
	public static bool IsWebHostPackage(string packageId)
	{
		if (string.Equals(packageId, "Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase)
			|| packageId.StartsWith("Microsoft.AspNetCore.", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		bool isHosting = string.Equals(packageId, "Microsoft.Extensions.Hosting", StringComparison.OrdinalIgnoreCase)
			|| packageId.StartsWith("Microsoft.Extensions.Hosting.", StringComparison.OrdinalIgnoreCase);

		return isHosting && !packageId.EndsWith(".Abstractions", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Determines whether an <c>Sdk</c> attribute pulls in a web or worker host framework.
	/// </summary>
	/// <param name="sdk">The project's <c>Sdk</c> attribute value.</param>
	/// <returns><see langword="true"/> for the Web, Razor, Blazor WebAssembly and Worker SDKs.</returns>
	public static bool IsWebHostSdk(string? sdk) =>
		!string.IsNullOrWhiteSpace(sdk)
		&& sdk.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(static entry => entry.Split('/')[0])
			.Any(entry => WebHostSdks.Contains(entry, StringComparer.OrdinalIgnoreCase));
}
