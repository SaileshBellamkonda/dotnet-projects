// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// A public type name with a product prefix that is tolerated, in the project that declares it.
/// </summary>
/// <param name="Name">The type name as declared, without the arity of a generic type; an interface keeps its letter I.</param>
/// <param name="Folder">The repository-relative folder of the project that declares the type, using forward slashes.</param>
internal sealed record GrandfatheredName(string Name, string Folder);

/// <summary>
/// The rule that a public type of the nettiller product carries no product prefix: a name that starts with <c>NetTiller</c> or <c>GoldBull</c> (an interface with the letter I in front of it) is grandfathered, so the list of such
/// names can only shrink, and a new one is a finding.
/// </summary>
/// <remarks>
/// <para>
/// The namespace already names the product, so a type named for what it is reads better at the call site than one that repeats the product. The rule reads the declarations of the sources below <c>src/nettiller</c> with the syntax
/// parser: a type counts when it is public and so is every type that holds it, whatever its kind (class, struct, record, record struct, interface, enumeration or delegate), and a generic type is known by its name without the arity.
/// A name that is declared in more than one file of one project (a partial type) is one name. An interface is judged without the letter I in front of its name, so <c>INetTillerBuilder</c> is a prefixed
/// name and <c>INetwork</c> is not; a class whose name merely starts with that letter is judged as written.
/// </para>
/// <para>
/// A grandfathered row is a name together with the folder of the project that declares it, and both must match: a new public type of the same name in another project is a new name and a finding, and a name that two projects
/// declare today has a row for each. The project of a file is the longest project folder that holds it. Every row must still be needed: a pair that no public type of the sources matches any more (the type was renamed, deleted,
/// made internal or moved to another project) is itself a finding, so deleting the last user of a name forces the list to shrink. The list is sorted by name and then by folder and holds each pair once.
/// </para>
/// </remarks>
internal static class TypeNamePrefixRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "type-name-prefix";

	private static readonly ImmutableArray<string> _prefixes = ["NetTiller", "GoldBull"];

	/// <summary>
	/// Gets the public type names that carry a product prefix and are tolerated, each paired with the folder of the project that declares it, sorted by name and then by folder in ordinal order. They are the types that existed
	/// when the rule was written; the list only shrinks, and a new type of the same name in another project is not tolerated.
	/// </summary>
	public static ImmutableArray<GrandfatheredName> Grandfathered { get; } =
	[
		new("INetTillerBuilder", "src/nettiller/Core"),
		new("INetTillerClient", "src/nettiller/Core"),
		new("INetTillerCommandActivities", "src/nettiller/DTFx/Abstractions"),
		new("INetTillerCommandSteps", "src/nettiller/Workflow/Abstractions"),
		new("INetTillerConfigActivities", "src/nettiller/DTFx/Abstractions"),
		new("INetTillerConfigSteps", "src/nettiller/Workflow/Abstractions"),
		new("INetTillerDeviceClient", "src/nettiller/Core"),
		new("INetTillerFileActivities", "src/nettiller/DTFx/Abstractions"),
		new("INetTillerFileSteps", "src/nettiller/Workflow/Abstractions"),
		new("INetTillerOperationFilter", "src/nettiller/Core"),
		new("NetTillerActivityOptions", "src/nettiller/DTFx/Activities"),
		new("NetTillerBuilderExtensions", "src/nettiller/Core"),
		new("NetTillerCapabilityBuilderExtensions", "src/nettiller/Core"),
		new("NetTillerContainerLabExtensions", "src/nettiller/ContainerLab"),
		new("NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions", "src/nettiller/DTFx/Activities"),
		new("NetTillerDTFxConstants", "src/nettiller/DTFx/Abstractions"),
		new("NetTillerDTFxDurableTaskWorkerBuilderExtensions", "src/nettiller/DTFx"),
		new("NetTillerException", "src/nettiller/Core"),
		new("NetTillerFailure", "src/nettiller/DTFx/Abstractions"),
		new("NetTillerFailure", "src/nettiller/Workflow/Abstractions"),
		new("NetTillerFailureKind", "src/nettiller/Core"),
		new("NetTillerHealth", "src/nettiller/Core"),
		new("NetTillerHealthChecks", "src/nettiller/Health"),
		new("NetTillerHealthChecksBuilderExtensions", "src/nettiller/Health"),
		new("NetTillerHealthOptions", "src/nettiller/Health"),
		new("NetTillerHealthSnapshot", "src/nettiller/Core"),
		new("NetTillerLeaseCounts", "src/nettiller/Core"),
		new("NetTillerOptions", "src/nettiller/Core"),
		new("NetTillerPoolCounts", "src/nettiller/Core"),
		new("NetTillerRollbackOutcome", "src/nettiller/DTFx/Abstractions"),
		new("NetTillerRollbackOutcome", "src/nettiller/Workflow/Abstractions"),
		new("NetTillerSshBuilderExtensions", "src/nettiller/Protocol/Ssh"),
		new("NetTillerStateBuilderExtensions", "src/nettiller/Core"),
		new("NetTillerStepOptions", "src/nettiller/Workflow/Steps"),
		new("NetTillerStructuredParserBuilderExtensions", "src/nettiller/Core"),
		new("NetTillerTelemetry", "src/nettiller/Core"),
		new("NetTillerTelemetryNames", "src/nettiller/Core"),
		new("NetTillerTelnetBuilderExtensions", "src/nettiller/Protocol/Telnet"),
		new("NetTillerTextExtractBuilderExtensions", "src/nettiller/Templates/TextExtract"),
		new("NetTillerWorkflowConstants", "src/nettiller/Workflow/Abstractions"),
		new("NetTillerWorkflowStepsWorkerBuilderExtensions", "src/nettiller/Workflow/Steps"),
		new("NetTillerWorkflowWorkerBuilderExtensions", "src/nettiller/Workflow"),
	];

	/// <summary>
	/// Finds the public types whose names carry a product prefix.
	/// </summary>
	/// <param name="files">The parsed sources.</param>
	/// <returns>The names as declared (an interface keeps its letter I), once each, in ordinal order.</returns>
	public static IReadOnlyList<string> FindPrefixedTypes(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		return [.. Declarations(files).Select(static declaration => declaration.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
	}

	/// <summary>
	/// Checks the public types against the list of tolerated names.
	/// </summary>
	/// <param name="files">The parsed sources.</param>
	/// <param name="projectFolders">The repository-relative folders of the projects, to tell which project declares a type.</param>
	/// <param name="grandfathered">The tolerated names with their projects, from <see cref="Grandfathered"/>.</param>
	/// <returns>One finding per prefixed name in a project where it is not tolerated, at its first declaration there, and one per tolerated pair that no public type matches any more.</returns>
	public static IReadOnlyList<SourceViolation> Check(IEnumerable<CSharpSourceFile> files, IReadOnlyCollection<string> projectFolders, IReadOnlyCollection<GrandfatheredName> grandfathered)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(projectFolders);
		ArgumentNullException.ThrowIfNull(grandfathered);

		HashSet<(string Name, string? Folder)> tolerated = [.. grandfathered.Select(static entry => (entry.Name, (string?)entry.Folder))];
		List<(string Name, string? Folder, string File, int Line)> declarations = [.. Declarations(files).Select(declaration => (declaration.Name, ProjectFolderOf(declaration.File, projectFolders), declaration.File, declaration.Line))];
		HashSet<(string Name, string? Folder)> found = [.. declarations.Select(static declaration => (declaration.Name, declaration.Folder))];
		List<SourceViolation> violations = [];

		foreach ((string name, _, string file, int line) in declarations.DistinctBy(static declaration => (declaration.Name, declaration.Folder)).Where(declaration => !tolerated.Contains((declaration.Name, declaration.Folder))))
		{
			violations.Add(new SourceViolation(file, line, RULE, $"'{name}' carries a product prefix: a public type of the product is named for what it is, without NetTiller or GoldBull in front; rename it, or, only for a name that exists already, add it to the grandfathered list."));
		}

		foreach (GrandfatheredName entry in grandfathered.Where(entry => !found.Contains((entry.Name, entry.Folder))))
		{
			violations.Add(new SourceViolation(FeatureVerbRules.SCAN_ROOT, 0, RULE, $"The grandfathered name '{entry.Name}' ({entry.Folder}) is not needed any more: no public type of that name carries a product prefix in that project; delete the entry."));
		}

		return violations;
	}

	/// <summary>
	/// Finds the folder of the project that holds a source file.
	/// </summary>
	/// <param name="path">The repository-relative path of the file, using forward slashes.</param>
	/// <param name="projectFolders">The repository-relative folders of the projects.</param>
	/// <returns>The longest project folder that contains the file; <see langword="null"/> when no folder does.</returns>
	public static string? ProjectFolderOf(string path, IEnumerable<string> projectFolders)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(projectFolders);

		return projectFolders
			.Where(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))
			.OrderByDescending(static folder => folder.Length)
			.FirstOrDefault();
	}

	// The public types whose names carry a prefix, in file and source order: a type counts when it and every type that holds it is public.
	private static IEnumerable<(string Name, string File, int Line)> Declarations(IEnumerable<CSharpSourceFile> files)
	{
		foreach (CSharpSourceFile file in files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal))
		{
			foreach (SyntaxNode node in file.Tree.GetRoot().DescendantNodes())
			{
				(string Name, bool IsInterface, SyntaxTokenList Modifiers)? declared = node switch
				{
					InterfaceDeclarationSyntax declaration => (declaration.Identifier.ValueText, true, declaration.Modifiers),
					BaseTypeDeclarationSyntax declaration => (declaration.Identifier.ValueText, false, declaration.Modifiers),
					DelegateDeclarationSyntax declaration => (declaration.Identifier.ValueText, false, declaration.Modifiers),
					_ => null,
				};

				if (declared is { } type
					&& type.Modifiers.Any(SyntaxKind.PublicKeyword)
					&& node.Ancestors().OfType<BaseTypeDeclarationSyntax>().All(static holder => holder.Modifiers.Any(SyntaxKind.PublicKeyword))
					&& HasPrefix(type.Name, type.IsInterface))
				{
					yield return (type.Name, file.RelativePath, CSharpSourceFile.LineOf(node));
				}
			}
		}
	}

	private static bool HasPrefix(string name, bool isInterface)
	{
		string judged = isInterface && name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) ? name[1..] : name;

		return _prefixes.Any(prefix => judged.StartsWith(prefix, StringComparison.Ordinal));
	}
}
