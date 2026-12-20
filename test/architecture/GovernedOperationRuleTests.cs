// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that an endpoint protocol package sends only through the operation runner, which is where policy, approval, the write gate, dry run, audit and health apply to a typed operation.
/// </summary>
/// <remarks>
/// <para>
/// The rule reads names, not calls that run. It holds two things that the source shows: a type that can put bytes on the wire (<see cref="WireTypes"/>) is named only inside the classes that carry the protocol, those whose name ends
/// in <c>Exchange</c>, <c>Connection</c> or <c>Connector</c>; and a package that names such a type also names <c>IDeviceOperationRunner</c> and calls <c>RunAsync</c>. It does not prove that every call of such a class sits inside the
/// work of an operation; the endpoint contract suite checks that a refused operation sends nothing.
/// </para>
/// <para>
/// The session transports are not judged: the session pipeline governs what they send (see <see cref="EndpointRegistrationRuleTests.SessionTransports"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class GovernedOperationRuleTests
{
	private const string PROBE = "NetTiller.Protocol.Acme";

	private const string RUNNER = "IDeviceOperationRunner";

	private const string RUN_CALL = "RunAsync";

	private const string GOVERNED_CLIENT = "internal sealed class AcmeClient(IDeviceOperationRunner runner) { void Get() => runner.RunAsync(default, default, default); }";

	private static readonly ImmutableArray<string> WireTypes =
		["ClientWebSocket", "HttpClient", "HttpClientHandler", "HttpMessageInvoker", "HttpWebRequest", "IHttpClientFactory", "NetworkStream", "QuicConnection", "QuicStream", "Socket", "SslStream", "TcpClient", "UdpClient", "WebRequest"];

	private static readonly ImmutableArray<string> CarrierSuffixes = ["Connection", "Connector", "Exchange"];

	/// <summary>
	/// Verifies the shapes that pass: the wire types inside a carrying class of a package that runs operations, names that only start like a wire type, a wire type in a comment or a string, and a package that has no way to the wire.
	/// </summary>
	/// <param name="source">The source that sits next to a client that runs its operations.</param>
	[Theory]
	[InlineData("internal sealed class AcmeHttpExchange { private readonly HttpClient _client; private sealed class Inner { Socket? Raw; } }")]
	[InlineData("internal sealed class AcmeConnection { private SslStream? _stream; } internal sealed class AcmeTlsConnector { TcpClient? Tcp; }")]
	[InlineData("internal sealed class AcmeHandlers { SocketsHttpHandler? Handler; SocketException? Error; SslStreamCertificateContext? Context; }")]
	[InlineData("/// <summary>No HttpClient here.</summary>\ninternal sealed class Note { const string TEXT = \"Socket\"; }")]
	public void Rule_AcceptsAWayToTheWireThatStaysBehindTheRunner(string source)
	{
		// Arrange
		CSharpSourceFile[] files = [Source("Client.cs", GOVERNED_CLIENT), Source("First.cs", source)];

		// Act
		List<string> violations = FindViolations(PROBE, files);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a package without a way to the wire needs no runner: the types of a protocol can exist before its operations do.
	/// </summary>
	[Fact]
	public void Rule_AcceptsAPackageThatCannotSend()
	{
		// Arrange
		CSharpSourceFile file = Source("First.cs", "public sealed record AcmeRequest(string Path);");

		// Act
		List<string> violations = FindViolations(PROBE, [file]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a wire type outside a carrying class is reported, wherever it is named: a field, a constructor parameter, a factory or an alias.
	/// </summary>
	/// <param name="source">The source that sits next to a client that runs its operations.</param>
	/// <param name="type">The wire type that the finding names.</param>
	[Theory]
	[InlineData("internal sealed class AcmeSender { private readonly HttpClient _client; }", "HttpClient")]
	[InlineData("internal sealed class AcmeSender(IHttpClientFactory factory) { }", "IHttpClientFactory")]
	[InlineData("internal static class AcmeHelper { static void Send() { using System.Net.Sockets.Socket socket = null!; } }", "Socket")]
	[InlineData("using Wire = System.Net.Security.SslStream;", "SslStream")]
	[InlineData("internal sealed class AcmeSender { private readonly HttpClientHandler _handler = new(); }", "HttpClientHandler")]
	[InlineData("internal static class AcmeHelper { static void Send() { var request = WebRequest.Create(default(Uri)!); } }", "WebRequest")]
	[InlineData("internal sealed class AcmeSender { HttpWebRequest? Request; }", "HttpWebRequest")]
	public void Rule_ReportsAWireTypeOutsideACarryingClass(string source, string type)
	{
		// Arrange
		CSharpSourceFile[] files = [Source("Client.cs", GOVERNED_CLIENT), Source("First.cs", source)];

		// Act
		List<string> violations = FindViolations(PROBE, files);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"{PROBE}: src/nettiller/Protocol/Acme/First.cs(1) names {type} outside a class whose name ends in Connection, Connector, Exchange", violation);
	}

	/// <summary>
	/// Verifies that a package that can send and runs no operation is reported, whether it never names the runner or names it and never runs anything on it.
	/// </summary>
	/// <param name="source">The source that sits next to a carrying class.</param>
	[Theory]
	[InlineData("internal sealed class AcmeClient(AcmeHttpExchange exchange) { void Get() => exchange.SendAsync(); }")]
	[InlineData("internal sealed class AcmeClient(IDeviceOperationRunner runner) { void Get() => runner.ProbeAsync(default); }")]
	public void Rule_ReportsAPackageThatSendsWithoutTheRunner(string source)
	{
		// Arrange
		CSharpSourceFile[] files = [Source("First.cs", "internal sealed class AcmeHttpExchange { HttpClient? Client; }"), Source("Client.cs", source)];

		// Act
		List<string> violations = FindViolations(PROBE, files);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"{PROBE} can send and runs no operation on {RUNNER}", violation);
	}

	/// <summary>
	/// Verifies, on the tree, that every endpoint protocol package sends only behind the operation runner. RESTCONF must be among the packages judged, so the rule cannot pass because it found none.
	/// </summary>
	[Fact]
	public void EndpointProtocolPackages_OnTheTree_ShouldSendOnlyThroughTheOperationRunner()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ImmutableArray<ProjectNode> packages = EndpointRegistrationRuleTests.EndpointProtocolPackages(graph);
		List<string> violations = [.. packages.SelectMany(package => FindViolations(package.Name, EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath)))];

		// Assert
		Assert.Contains("NetTiller.Protocol.RestConf", packages.Select(static package => package.Name));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol packages that can send around the operation runner", violations));
	}

	private static List<string> FindViolations(string package, IReadOnlyList<CSharpSourceFile> files)
	{
		(CSharpSourceFile File, IdentifierNameSyntax Name)[] wire =
		[
			.. files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>()
				.Where(static name => WireTypes.Contains(name.Identifier.ValueText, StringComparer.Ordinal))
				.Select(name => (file, name))),
		];

		if (wire.Length == 0)
		{
			return [];
		}

		List<string> violations =
		[
			.. wire
				.Where(static use => !IsInACarryingClass(use.Name))
				.Select(use => $"{package}: {use.File.RelativePath}({CSharpSourceFile.LineOf(use.Name)}) names {use.Name.Identifier.ValueText} outside a class whose name ends in {string.Join(", ", CarrierSuffixes)}")
				.Distinct(StringComparer.Ordinal),
		];

		bool namesTheRunner = files.Any(static file => file.Tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Any(static name => name.Identifier.ValueText == RUNNER));
		bool runs = files.Any(static file => file.Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
			.Any(static call => call.Expression is MemberAccessExpressionSyntax access && access.Name.Identifier.ValueText == RUN_CALL));

		if (!namesTheRunner || !runs)
		{
			violations.Add($"{package} can send and runs no operation on {RUNNER}");
		}

		return violations;
	}

	private static bool IsInACarryingClass(SyntaxNode node) =>
		node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(static type => CarrierSuffixes.Any(suffix => type.Identifier.ValueText.EndsWith(suffix, StringComparison.Ordinal)));

	private static CSharpSourceFile Source(string fileName, string text) => CSharpSourceFile.Parse($"src/nettiller/Protocol/Acme/{fileName}", text);
}
