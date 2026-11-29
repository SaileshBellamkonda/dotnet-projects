// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that the constructor of the client does not create the services that it is given: a service that the constructor takes as a parameter, and every implementation of a contract that it takes, comes from the
/// container, so a host can replace it. The probes prove that the rule fails on each way of creating one and stays quiet on the services that the client owns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ClientConstructorRuleTests
{
	private const string TYPES =
		"namespace Probe; public interface IDetector { } public class SignatureDetector : IDetector { } public sealed class FancyDetector : SignatureDetector { } public interface IRetry { } public sealed class FixedRetry : IRetry { } "
		+ "public sealed class ConfigNormalizer { } public interface IFilter { } public sealed class TelemetryFilter : IFilter { } public sealed class Resolver { } public sealed class Pool { } public sealed class Unrelated : System.IDisposable { public void Dispose() { } }";

	private const string PARAMETERS = "IDetector detector, ConfigNormalizer normalizer, IEnumerable<IRetry>? retries = null, IEnumerable<IFilter>? filters = null";

	/// <summary>
	/// Verifies that the services that the client must not create are derived from its parameters: each parameter type that a source declares, with every type that implements or derives from it, and nothing that the constructor does
	/// not take (the types that only look related by name, the type arguments of the wrappers around a contract included).
	/// </summary>
	[Fact]
	public void ForbiddenTypes_OnTheParametersOfTheConstructor_ListsTheContractsAndTheirImplementations()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, string.Empty))];

		// Act
		FrozenSet<string> forbidden = ClientConstructorRules.ForbiddenTypes(sources);

		// Assert
		Assert.Equal(
			["ConfigNormalizer", "FancyDetector", "FixedRetry", "IDetector", "IFilter", "IRetry", "SignatureDetector", "TelemetryFilter"],
			forbidden.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the derivation follows a chain whatever the order of the declarations: a type that derives from a descendant is found although its declaration comes before the declarations of its ancestors, so one pass over
	/// the declarations is not enough.
	/// </summary>
	[Fact]
	public void ForbiddenTypes_OnADescendantDeclaredBeforeItsAncestors_FindsTheWholeChain()
	{
		// Arrange
		CSharpSourceFile early = Source("src/nettiller/Core/Early.cs", "namespace Probe; public sealed class LeafDetector : FancyDetector { } public class DeepDetector : LeafDetector { }");
		CSharpSourceFile[] sources = [early, Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, string.Empty))];

		// Act
		FrozenSet<string> forbidden = ClientConstructorRules.ForbiddenTypes(sources);

		// Assert
		Assert.Equal(
			["ConfigNormalizer", "DeepDetector", "FancyDetector", "FixedRetry", "IDetector", "IFilter", "IRetry", "LeafDetector", "SignatureDetector", "TelemetryFilter"],
			forbidden.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that each way of creating a service that the constructor is given is reported once, with the type that it creates: a plain creation of an implementation, of a derived implementation, of an injected concrete
	/// type, a qualified name, a target-typed creation through a field or a local, a creation inside a collection or a lambda, and one in the initializer that chains to another constructor.
	/// </summary>
	/// <param name="body">The statements of the constructor body.</param>
	/// <param name="type">The type that the finding names.</param>
	[Theory]
	[InlineData("_detector = new SignatureDetector();", "SignatureDetector")]
	[InlineData("_detector = new FancyDetector();", "FancyDetector")]
	[InlineData("_normalizer = new ConfigNormalizer();", "ConfigNormalizer")]
	[InlineData("_retry = new FixedRetry();", "FixedRetry")]
	[InlineData("_detector = new Probe.SignatureDetector();", "SignatureDetector")]
	[InlineData("_detector = new global::Probe.SignatureDetector();", "SignatureDetector")]
	[InlineData("_signature = new();", "SignatureDetector")]
	[InlineData("ConfigNormalizer local = new();", "ConfigNormalizer")]
	[InlineData("IReadOnlyList<IRetry> all = [new FixedRetry()];", "FixedRetry")]
	[InlineData("Func<IDetector> make = () => new SignatureDetector();", "SignatureDetector")]
	[InlineData("_detector = flag ? detector : new SignatureDetector();", "SignatureDetector")]
	public void Check_OnAServiceThatTheConstructorCreates_ReportsIt(string body, string type)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, body))];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("client-constructor", violation.Rule);
		Assert.Equal("src/nettiller/Core/NetTillerClient.cs", violation.File);
		Assert.Contains($"'{type}'", violation.Detail, StringComparison.Ordinal);
		Assert.Equal(13, violation.Line);
	}

	/// <summary>
	/// Verifies that the creation in the initializer that chains one constructor to another is read like the body.
	/// </summary>
	[Fact]
	public void Check_OnAServiceCreatedInTheChainingInitializer_ReportsIt()
	{
		// Arrange
		string client = "namespace Probe;\n\ninternal sealed class NetTillerClient\n{\n\tinternal NetTillerClient(IDetector detector)\n\t{\n\t}\n\n\tinternal NetTillerClient()\n\t\t: this(new SignatureDetector())\n\t{\n\t}\n}\n";
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", client)];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(10, violation.Line);
	}

	/// <summary>
	/// Verifies what the rule leaves alone: the services that the client owns and that no parameter names (a resolver, a pool), values that come from the parameters, types of the framework, and a creation outside the constructor
	/// (a field initializer, another method, and a helper that the constructor calls, which the rule does not follow).
	/// </summary>
	/// <param name="body">The statements of the constructor body.</param>
	[Theory]
	[InlineData("_resolver = new Resolver();")]
	[InlineData("_pool = flag ? new Pool() : null;")]
	[InlineData("_detector = detector; _normalizer = normalizer;")]
	[InlineData("List<int> items = new(); object gate = new object(); _ = items; _ = gate;")]
	[InlineData("_unrelated = new Unrelated();")]
	[InlineData("_detector = Create();")]
	[InlineData("_signature = null;")]
	public void Check_OnAServiceTheClientOwnsOrReceives_ReportsNothing(string body)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, body))];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a constructor that sits in another part of the partial client is read too, and that a creation in a part of the client outside any constructor is not a finding.
	/// </summary>
	[Fact]
	public void Check_OnTheOtherPartsOfThePartialClient_ReadsEveryConstructor()
	{
		// Arrange
		string other = "namespace Probe;\n\ninternal sealed partial class NetTillerClient\n{\n\tprivate readonly IDetector _viaField = new SignatureDetector();\n\n\tinternal NetTillerClient(IDetector detector, int extra)\n\t{\n\t\t_ = new FixedRetry();\n\t}\n\n\tprivate IDetector Make() => new SignatureDetector();\n}\n";
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, string.Empty).Replace("internal sealed class", "internal sealed partial class", StringComparison.Ordinal)), Source("src/nettiller/Core/NetTillerClient.Open.cs", other)];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/NetTillerClient.Open.cs", violation.File);
		Assert.Equal(9, violation.Line);
		Assert.Contains("'FixedRetry'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an allowance keeps one creation quiet by the name of the type, that a creation of another forbidden type is still reported, and that an allowance that no creation needs any more is itself a finding.
	/// </summary>
	[Fact]
	public void Check_OnAnAllowance_KeepsThatTypeQuietAndReportsAStaleEntry()
	{
		// Arrange
		CSharpSourceFile[] used = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_filter = new TelemetryFilter(); _detector = new SignatureDetector();"))];
		CSharpSourceFile[] unused = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_detector = detector;"))];
		ClientConstructorAllowance[] allowances = [new("TelemetryFilter", "The client puts its own filter in front of the registered ones.")];

		// Act
		IReadOnlyList<SourceViolation> remaining = ClientConstructorRules.Check(used, allowances);
		IReadOnlyList<SourceViolation> stale = ClientConstructorRules.Check(unused, allowances);

		// Assert
		SourceViolation left = Assert.Single(remaining);
		Assert.Contains("'SignatureDetector'", left.Detail, StringComparison.Ordinal);
		SourceViolation entry = Assert.Single(stale);
		Assert.Contains("allowance for 'TelemetryFilter' is not needed any more", entry.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an allowance may name a type that is not derived as forbidden (the client builds its own machinery, which no parameter names): it keeps nothing quiet because nothing is reported, but it is needed while the
	/// constructor creates the type and is a stale entry when it does not.
	/// </summary>
	[Fact]
	public void Check_OnAnAllowanceForAnOwnedType_IsNeededWhileTheConstructorCreatesIt()
	{
		// Arrange
		CSharpSourceFile[] creating = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_resolver = new Resolver();"))];
		CSharpSourceFile[] idle = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_resolver = null!;"))];
		ClientConstructorAllowance[] allowances = [new("Resolver", "The client builds its own resolver; no seam holds it.")];

		// Act
		IReadOnlyList<SourceViolation> needed = ClientConstructorRules.Check(creating, allowances);
		IReadOnlyList<SourceViolation> stale = ClientConstructorRules.Check(idle, allowances);

		// Assert
		Assert.Empty(needed);
		Assert.Contains("allowance for 'Resolver' is not needed any more", Assert.Single(stale).Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an allowance is also needed when the creation is in a method of the client that the constructor calls by name, one level deep (also written <c>this.Name</c>): a method that nobody calls, and a method that is
	/// only reached through another helper, do not count. The findings do not follow helpers; only the allowances do, so a forbidden type that a helper creates stays unreported.
	/// </summary>
	/// <param name="body">The statements of the constructor body.</param>
	/// <param name="stale">Whether the allowance is a stale entry.</param>
	[Theory]
	[InlineData("_resolver = MakeResolver();", false)]
	[InlineData("_resolver = this.MakeResolver();", false)]
	[InlineData("_resolver = detector is null ? null! : MakeResolver();", false)]
	[InlineData("_resolver = null!;", true)]
	[InlineData("_resolver = OuterResolver();", true)]
	[InlineData("_resolver = other.MakeResolver();", true)]
	public void Check_OnAnAllowanceForATypeThatAHelperCreates_IsNeededWhileTheConstructorCallsTheHelper(string body, bool stale)
	{
		// Arrange
		string helpers = "private static Resolver MakeResolver() => new Resolver();\n\tprivate static Resolver OuterResolver() => MakeResolver();\n\tprivate static IDetector Quiet() => new SignatureDetector();";
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, body, helpers))];
		ClientConstructorAllowance[] allowances = [new("Resolver", "The client builds its own resolver; no seam holds it.")];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, allowances);

		// Assert
		Assert.Equal(stale ? 1 : 0, violations.Count);
		Assert.All(violations, static violation => Assert.Contains("allowance for 'Resolver' is not needed any more", violation.Detail, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a method of another class with the name of a helper that the constructor calls does not keep an allowance needed: only the methods of the client count.
	/// </summary>
	[Fact]
	public void Check_OnAHelperThatAnotherClassDeclares_DoesNotKeepAnAllowanceNeeded()
	{
		// Arrange
		CSharpSourceFile other = Source("src/nettiller/Core/Other.cs", "namespace Probe; internal static class Other { internal static Resolver MakeResolver() => new Resolver(); }");
		CSharpSourceFile[] sources = [Source("src/nettiller/Core/Types.cs", TYPES), other, Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_resolver = MakeResolver();"))];
		ClientConstructorAllowance[] allowances = [new("Resolver", "The client builds its own resolver; no seam holds it.")];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(sources, allowances);

		// Assert
		Assert.Contains("allowance for 'Resolver' is not needed any more", Assert.Single(violations).Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a static constructor is not the constructor of the client that the rule reads (it runs once for the type and is given no service), and that a target-typed creation assigned to a property of the client is typed by the
	/// declared type of the property, like a field.
	/// </summary>
	[Fact]
	public void Check_OnAStaticConstructorAndAProperty_ReadsOnlyTheInstanceConstructorAndTypesTheProperty()
	{
		// Arrange
		CSharpSourceFile[] staticOnly = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "_detector = detector;", "static NetTillerClient() { _ = new SignatureDetector(); }"))];
		CSharpSourceFile[] property = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", Client(PARAMETERS, "Signature = new();", "private SignatureDetector Signature { get; set; } = default!;"))];

		// Act
		IReadOnlyList<SourceViolation> quiet = ClientConstructorRules.Check(staticOnly, []);
		IReadOnlyList<SourceViolation> typed = ClientConstructorRules.Check(property, []);

		// Assert
		Assert.Empty(quiet);
		SourceViolation violation = Assert.Single(typed);
		Assert.Contains("'SignatureDetector'", violation.Detail, StringComparison.Ordinal);
		Assert.Equal(13, violation.Line);
	}

	/// <summary>
	/// Verifies that a tree without the client, or a client without a constructor, is a finding and not a pass.
	/// </summary>
	[Fact]
	public void Check_OnSourcesWithoutAClientConstructor_ReportsThatItWasNotFound()
	{
		// Arrange
		CSharpSourceFile[] noClient = [Source("src/nettiller/Core/Types.cs", TYPES)];
		CSharpSourceFile[] noConstructor = [Source("src/nettiller/Core/Types.cs", TYPES), Source("src/nettiller/Core/NetTillerClient.cs", "namespace Probe; internal sealed class NetTillerClient { }")];

		// Act
		IReadOnlyList<SourceViolation> first = ClientConstructorRules.Check(noClient, []);
		IReadOnlyList<SourceViolation> second = ClientConstructorRules.Check(noConstructor, []);

		// Assert
		Assert.Contains("constructor of NetTillerClient was not found", Assert.Single(first).Detail, StringComparison.Ordinal);
		Assert.Contains("constructor of NetTillerClient was not found", Assert.Single(second).Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, on the tree, that the constructor of the client creates no service that it is given except the allowed ones, and that the rule reads what it should: the contracts and implementations that the client is given are
	/// forbidden, written as literals, and the allowances are the seven creations of the client that are not behind a seam today, written as literals (each is needed, or the rule reports it as stale).
	/// </summary>
	[Fact]
	public void ClientConstructor_OnTheTree_ShouldCreateNoServiceThatItIsGiven()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files =
		[
			.. RepositoryFiles.Enumerate(root, ClientConstructorRules.SCAN_ROOT)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(root, path)),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = ClientConstructorRules.Check(files, ClientConstructorRules.Allowances);
		FrozenSet<string> forbidden = ClientConstructorRules.ForbiddenTypes(files);

		// Assert
		Assert.All(
			["IDeviceTypeDetector", "SignatureDeviceTypeDetector", "IDeviceLeaseCoordinator", "InProcessDeviceLeaseCoordinator", "ConfigNormalizer", "IConnectRetryPolicy", "IDeviceSessionFactory", "INetTillerOperationFilter", "TelemetryOperationFilter", "ISessionTranscriptSink", "FileSessionTranscriptSink"],
			name => Assert.True(forbidden.Contains(name), $"{name} is not forbidden."));
		Assert.Equal(
			["ConnectionGuardChain", "DeviceConnectionResolver", "FileSessionTranscriptSink", "OperationPipeline", "SessionPool", "SessionPoolTelemetry", "TelemetryOperationFilter"],
			ClientConstructorRules.Allowances.Select(static allowance => allowance.Type));
		Assert.All(ClientConstructorRules.Allowances, static allowance => Assert.False(string.IsNullOrWhiteSpace(allowance.Reason)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Services that the constructor of the client creates although it is given them", [.. violations.Select(static violation => violation.ToString())]));
	}

	// The client of a probe: the constructor body starts on line 13, so every finding of a one-line body is on that line.
	private static string Client(string parameters, string body, string members = "") =>
		"namespace Probe;\n\ninternal sealed class NetTillerClient\n{\n\tprivate IDetector _detector = default!;\n\tprivate SignatureDetector _signature = default!;\n\tprivate ConfigNormalizer _normalizer = default!;\n\tprivate Resolver _resolver = default!;\n\tprivate Pool? _pool;\n"
		+ $"\n\tinternal NetTillerClient({parameters})\n\t{{\n{body}\n\t}}\n\n\tprivate static IDetector Create() => new SignatureDetector();\n\n\t{members}\n}}\n";

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);
}
