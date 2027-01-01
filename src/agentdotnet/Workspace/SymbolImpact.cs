// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// A member or type that uses a symbol.
/// </summary>
/// <param name="Id">The symbol id of the member.</param>
/// <param name="Name">The name with its containing types and parameters, for display.</param>
/// <param name="Project">The full path of the project that holds the uses.</param>
/// <param name="References">The uses inside the member, ordered by file and position.</param>
public sealed record ReferencingMember(string Id, string Name, string Project, IReadOnlyList<SymbolLocation> References);

/// <summary>
/// A test project that a change of a symbol can reach.
/// </summary>
/// <param name="Project">The full path of the test project.</param>
/// <param name="Reason">Why the change reaches it.</param>
public sealed record ReachingTestProject(string Project, string Reason);

/// <summary>
/// What a change of one symbol can reach, as far as the compiler sees it.
/// </summary>
/// <remarks>
/// Uses by reflection, by name in dependency injection or configuration, and from source outside the solution are not
/// seen, so an empty list does not prove that nothing is affected.
/// </remarks>
/// <param name="Members">The members that use the symbol, ordered by id and project.</param>
/// <param name="Projects">The full paths of the projects that declare or use the symbol, ordered.</param>
/// <param name="TestProjects">The test projects that are, or depend on, one of <paramref name="Projects"/>.</param>
/// <param name="OmittedMemberCount">How many members were left out to keep the list short.</param>
/// <param name="BrokenProjects">
/// The declaring projects and those depending on them that have compile errors, ordered by path.
/// </param>
/// <param name="IsComplete">
/// <see langword="false"/> when the solution was not loaded or evaluated whole, or a searched project does not compile,
/// so that there may be more.
/// </param>
public sealed record SymbolImpact(
	IReadOnlyList<ReferencingMember> Members,
	IReadOnlyList<string> Projects,
	IReadOnlyList<ReachingTestProject> TestProjects,
	int OmittedMemberCount,
	IReadOnlyList<UnknownProject> BrokenProjects,
	bool IsComplete);
