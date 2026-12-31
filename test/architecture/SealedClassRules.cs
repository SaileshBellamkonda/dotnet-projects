// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>A public class that stays open for inheritance.</summary>
/// <param name="Name">The simple name of the class.</param>
/// <param name="Reason">Why something derives from it.</param>
internal sealed record SealedClassAllowance(string Name, string Reason);

/// <summary>
/// The rule that a public class is sealed unless it is listed with a reason: unsealing a class later breaks no caller, sealing one does.
/// </summary>
/// <remarks>
/// <para>
/// A class is judged over all its partial declarations: it passes when one of them says <c>sealed</c>, <c>abstract</c> or
/// <c>static</c>. Records are not judged, nor is a class whose name ends with <c>Exception</c>, nor a partial class below a folder of
/// Blazor components, whose other half the Razor compiler writes. A class nested in a type that is not public is not public.
/// </para>
/// </remarks>
internal static class SealedClassRules
{
	/// <summary>The folders whose partial classes are Razor components.</summary>
	private static readonly string[] _componentFolders = ["src/foundation/Ui/", "src/workflow/Ui/"];

	/// <summary>The classes that are not sealed on purpose.</summary>
	internal static readonly IReadOnlyList<SealedClassAllowance> Allowances =
	[
		new("AdvisoryLock", "Base of the sealed AdvisoryTransactionLock; its constructor is internal, so only its own assembly derives from it."),
		new("ContainerBuilder", "Open in Testcontainers for .NET, whose API the copy keeps; the generic class of the same name is the base of every module builder."),
		new("ContainerConfiguration", "Base of the module configurations."),
		new("DockerContainer", "Base of the module containers."),
		new("ExecutionCompletedRecord", "Base of the sealed ContinueAsNewRecord."),
		new("FilterByProperty", "Base of the sealed FilterByReuseHash."),
		new("HealthcheckConfig", "Modules derive a preset health check from it."),
		new("IgnoreFile", "Base of DockerIgnoreFile."),
		new("ImageFromDockerfileBuilder", "Open in Testcontainers for .NET, whose API the copy keeps."),
		new("NetworkBuilder", "Base of the builder for an existing network."),
		new("PolicyRule", "Base of the sealed, experimental TypedOperationRule, which keeps the experimental conditions off the type that hosts bind."),
		new("ResourceConfiguration", "Base of the container, network and volume configurations."),
		new("SapGuiMockElement", "Base of the sealed controls of the SAP GUI mock; its constructor is internal, so only its own assembly derives from it."),
		new("ServiceNowParms", "Base of ServiceNowParmsExtended."),
		new("ServiceNowResult", "Generic base of the two sealed result types."),
		new("SshOperationMiddlewareContext", "Used as is for a custom channel open, and the base of the context of each kind of client operation."),
		new("SshRequestMiddlewareContext", "Used as is for a custom channel open or request, and the base of the context of each kind of server request."),
		new("VolumeBuilder", "Base of the builder for an existing volume."),
		new("WaitStrategy", "Base of the wait strategy for mapped port bindings."),
	];

	/// <summary>Finds the public classes that are open for inheritance, listed or not.</summary>
	/// <param name="sources">The repository-relative path and the text of each source file.</param>
	/// <returns>The simple name and the file of each, ordered by name.</returns>
	internal static IReadOnlyList<(string Name, string Path)> OpenClasses(IEnumerable<(string Path, string Text)> sources)
	{
		List<(string Name, string Key, string Path, bool Closed)> declarations = [];
		foreach ((string path, string text) in sources)
		{
			foreach (ClassDeclarationSyntax type in CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
			{
				if (!IsPublic(type) || type.Identifier.Text.EndsWith("Exception", StringComparison.Ordinal))
				{
					continue;
				}

				bool component = type.Modifiers.Any(SyntaxKind.PartialKeyword)
					&& _componentFolders.Any(folder => path.StartsWith(folder, StringComparison.Ordinal));
				bool closed = component
					|| type.Modifiers.Any(SyntaxKind.SealedKeyword)
					|| type.Modifiers.Any(SyntaxKind.AbstractKeyword)
					|| type.Modifiers.Any(SyntaxKind.StaticKeyword);
				declarations.Add((type.Identifier.Text, Key(type), path, closed));
			}
		}

		return
		[
			.. declarations
				.GroupBy(static declaration => declaration.Key, StringComparer.Ordinal)
				.Where(static type => !type.Any(static declaration => declaration.Closed))
				.Select(static type => (type.First().Name, type.First().Path))
				.OrderBy(static type => type.Name, StringComparer.Ordinal),
		];
	}

	private static bool IsPublic(BaseTypeDeclarationSyntax type)
		=> type.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().All(static node => node.Modifiers.Any(SyntaxKind.PublicKeyword));

	// The namespace, the containing types and the number of type parameters tell classes of one name apart.
	private static string Key(ClassDeclarationSyntax type)
		=> string.Join('.', type.AncestorsAndSelf()
			.Select(static node => node switch
			{
				BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
				TypeDeclarationSyntax declared => $"{declared.Identifier.Text}`{declared.Arity}",
				_ => null,
			})
			.OfType<string>()
			.Reverse());
}
