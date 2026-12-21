// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that every endpoint protocol package of the nettiller product registers its descriptor: each public <c>Use...Protocol</c> verb of the package leads to a call of <c>AddEndpointProtocol</c>, and that call passes
/// the owner constant of the package. The endpoint registry is what leases, governance, telemetry and the feature catalog read, so a protocol that skips it is invisible to all of them.
/// </summary>
/// <remarks>
/// <para>
/// An endpoint protocol package is a protocol package that is not a session transport. SSH and Telnet are session transports: they register a transport factory and their operations run through the session pipeline, so they have no
/// endpoint descriptor. A new protocol package is an endpoint protocol until it is added to <see cref="SessionTransports"/>.
/// </para>
/// <para>
/// A package without a C# source is not judged: its projects exist before its code does, and the library-verb rule already asks every library for a verb. The call is followed through methods of the package by their simple names,
/// which is enough for a verb that hands over to an overload or to a private method.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class EndpointRegistrationRuleTests
{
	private const string PROBE = "NetTiller.Protocol.Acme";

	private const string REGISTER_VERB = "AddEndpointProtocol";

	private const string OWNER_NAME = "OWNER";

	/// <summary>
	/// Gets the protocol packages that are session transports and not endpoint protocols.
	/// </summary>
	internal static ImmutableArray<string> SessionTransports { get; } = ["NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet"];

	/// <summary>
	/// Verifies the shapes that pass: a verb that registers in its body, overloads that hand over to a private method, the static form of the call, and a package that has no source yet.
	/// </summary>
	/// <param name="source">The only source of the probe package, or an empty string for a package without one.</param>
	[Theory]
	[InlineData("")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => b.AddEndpointProtocol(OWNER, D); }")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => Register(b); public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b, string s) => b.UseAcmeProtocol(); private static INetTillerBuilder Register(INetTillerBuilder b) { b.AddEndpointProtocol(V.OWNER, D); return b; } }")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => EndpointBuilderExtensions.AddEndpointProtocol(b, OWNER, D); }")]
	public void Rule_AcceptsAVerbThatRegistersTheDescriptor(string source)
	{
		// Arrange
		CSharpSourceFile[] files = string.IsNullOrEmpty(source) ? [] : [Source(source)];

		// Act
		List<string> violations = FindViolations(PROBE, files);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the shapes that are reported: a package with code and no verb, a verb that is not public, a verb that registers nothing, a registration that no verb reaches, and an owner that is not the owner constant.
	/// </summary>
	/// <param name="source">The only source of the probe package.</param>
	/// <param name="expected">A part of the finding.</param>
	[Theory]
	[InlineData("public sealed class AcmeClient { }", "declares no public Use...Protocol verb")]
	[InlineData("internal static class V { internal static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => b.AddEndpointProtocol(OWNER, D); }", "declares no public Use...Protocol verb")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => b; }", "UseAcmeProtocol registers no endpoint descriptor")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => b; public static INetTillerBuilder AddAcme(this INetTillerBuilder b) => b.AddEndpointProtocol(OWNER, D); }", "UseAcmeProtocol registers no endpoint descriptor")]
	[InlineData("public static class V { public static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder b) => b.AddEndpointProtocol(\"GoldBull.NetTiller.Protocol.Acme\", D); }", "without the OWNER constant")]
	public void Rule_ReportsAPackageThatDoesNotRegisterItsDescriptor(string source, string expected)
	{
		// Arrange
		CSharpSourceFile file = Source(source);

		// Act
		List<string> violations = FindViolations(PROBE, [file]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains(expected, violation, StringComparison.Ordinal);
		Assert.StartsWith(PROBE, violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, on the tree, that every endpoint protocol package registers its descriptor. RESTCONF must be among the packages judged, so the rule cannot pass because it found none, and the session transports it leaves out must
	/// exist, so the list cannot go stale.
	/// </summary>
	[Fact]
	public void EndpointProtocolPackages_OnTheTree_ShouldRegisterADescriptor()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ImmutableArray<ProjectNode> packages = EndpointProtocolPackages(graph);
		List<string> violations = [.. packages.SelectMany(package => FindViolations(package.Name, ReadSources(graph.RepositoryRoot, package.RelativePath)))];
		IReadOnlyList<CSharpSourceFile> restConf = ReadSources(graph.RepositoryRoot, Assert.Single(packages, static package => package.Name == "NetTiller.Protocol.RestConf").RelativePath);

		// Assert: sources and a verb were read for RESTCONF, so the rule did not pass for lack of them.
		Assert.NotEmpty(restConf);
		Assert.Contains("UseRestConfProtocol", VerbsOf(MethodsOf(restConf)));
		Assert.All(SessionTransports, name => Assert.NotNull(graph.Find(name)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Endpoint protocol packages that do not register their descriptor", violations));
	}

	/// <summary>
	/// Gets the endpoint protocol packages: the protocol packages that are not session transports.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>The packages in the order of the graph.</returns>
	internal static ImmutableArray<ProjectNode> EndpointProtocolPackages(ProjectReferenceGraph graph) =>
		[.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsProtocolProject(project.Name) && !SessionTransports.Contains(project.Name, StringComparer.Ordinal))];

	/// <summary>
	/// Reads the C# sources of one project from disk, without its build output and without the projects nested in its folder. The files are read whether git tracks them or not, so a new package is judged before its first commit.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="projectPath">The repository-relative path of the project file, using forward slashes.</param>
	/// <returns>The parsed sources.</returns>
	internal static IReadOnlyList<CSharpSourceFile> ReadSources(string repositoryRoot, string projectPath)
	{
		string folder = projectPath[..projectPath.LastIndexOf('/')];
		string[] paths =
		[
			.. Directory.EnumerateFiles(Path.Combine(repositoryRoot, folder), "*", SearchOption.AllDirectories)
				.Select(file => Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/'))
				.Where(path => !path[folder.Length..].Split('/').Any(static segment => segment is "bin" or "obj"))
				.Order(StringComparer.Ordinal),
		];

		return [.. EngineSeamRules.SelectOwnFiles(projectPath, paths).Where(static path => path.EndsWith(".cs", StringComparison.Ordinal)).Select(path => CSharpSourceFile.Load(repositoryRoot, path))];
	}

	private static List<string> FindViolations(string project, IReadOnlyList<CSharpSourceFile> files)
	{
		if (files.Count == 0)
		{
			return [];
		}

		MethodDeclarationSyntax[] methods = MethodsOf(files);
		ILookup<string, MethodDeclarationSyntax> byName = methods.ToLookup(static method => method.Identifier.ValueText, StringComparer.Ordinal);
		string[] verbs = VerbsOf(methods);
		List<string> violations = [];

		if (verbs.Length == 0)
		{
			violations.Add($"{project} declares no public Use...Protocol verb that registers its endpoint descriptor");
		}

		violations.AddRange(verbs.Where(verb => !ReachesRegistration(verb, byName)).Select(verb => $"{project}: {verb} registers no endpoint descriptor through {REGISTER_VERB}"));

		foreach (CSharpSourceFile file in files)
		{
			violations.AddRange(
				file.Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
					.Where(static call => InvokedName(call) == REGISTER_VERB && !PassesTheOwnerConstant(call))
					.Select(call => $"{project}: {file.RelativePath}({CSharpSourceFile.LineOf(call)}) calls {REGISTER_VERB} without the {OWNER_NAME} constant of the package"));
		}

		return violations;
	}

	private static MethodDeclarationSyntax[] MethodsOf(IReadOnlyList<CSharpSourceFile> files) =>
		[.. files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())];

	private static string[] VerbsOf(IEnumerable<MethodDeclarationSyntax> methods) =>
		[.. methods.Where(static method => IsProtocolVerb(method)).Select(static method => method.Identifier.ValueText).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

	private static bool IsProtocolVerb(MethodDeclarationSyntax method) =>
		method.Identifier.ValueText.StartsWith("Use", StringComparison.Ordinal)
		&& method.Identifier.ValueText.EndsWith("Protocol", StringComparison.Ordinal)
		&& method.Modifiers.Any(SyntaxKind.PublicKeyword)
		&& method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true;

	private static bool ReachesRegistration(string verb, ILookup<string, MethodDeclarationSyntax> byName)
	{
		HashSet<string> visited = new(StringComparer.Ordinal) { verb };
		Queue<string> pending = new([verb]);

		while (pending.TryDequeue(out string? current))
		{
			foreach (string called in byName[current].SelectMany(static method => method.DescendantNodes().OfType<InvocationExpressionSyntax>()).Select(InvokedName))
			{
				if (called == REGISTER_VERB)
				{
					return true;
				}

				if (byName.Contains(called) && visited.Add(called))
				{
					pending.Enqueue(called);
				}
			}
		}

		return false;
	}

	private static string InvokedName(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		_ => string.Empty,
	};

	// The owner is the first argument of the extension form and the second of the static form, which also passes the builder.
	private static bool PassesTheOwnerConstant(InvocationExpressionSyntax call)
	{
		SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
		ArgumentSyntax? owner = arguments.FirstOrDefault(static argument => argument.NameColon?.Name.Identifier.ValueText == "owner")
			?? arguments.Skip(arguments.Count == 3 ? 1 : 0).FirstOrDefault();

		return owner?.Expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText == OWNER_NAME,
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == OWNER_NAME,
			_ => false,
		};
	}

	private static CSharpSourceFile Source(string text) => CSharpSourceFile.Parse("src/nettiller/Protocol/Acme/First.cs", text);
}
