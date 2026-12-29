// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the credential-logging rule: a named HTTP client of the libraries is never left with the default factory loggers by
/// accident. See <see cref="CredentialLoggingRules"/> for the rule.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads code only. The controls feed samples to the same rule function, so a pattern that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class CredentialLoggingRuleTests
{
	/// <summary>
	/// The path that the samples of the controls claim to have; it lies in a scanned folder.
	/// </summary>
	private const string SAMPLE_PATH = "src/foundation/Sample/Sample.cs";

	/// <summary>
	/// Verifies that every file under <c>src/</c> that registers a named HTTP client makes a logging choice for it.
	/// </summary>
	[Fact]
	public void NamedHttpClients_ShouldMakeALoggingChoice()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadScannedFiles(root);

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.Scan(files, CredentialLoggingRules.ScannedPaths);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Named HTTP clients without UseCredentialSafeLogging or RemoveAllLoggers", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the registrations it exists for, so that a moved folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void ScannedPaths_ShouldHoldTheRegistrationsOfTheLibraries()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> files = [.. LoadScannedFiles(root).Select(static file => file.RelativePath)];

		// Assert
		Assert.Contains("src/foundation/Http/HttpServiceCollectionExtensions.cs", files);
		Assert.Contains("src/foundation/Ui/UiApiClientServiceCollectionExtensions.cs", files);
		Assert.Contains("src/workflow/Api/Client/WorkflowApiClientServiceCollectionExtensions.cs", files);
		Assert.Contains("src/servicenow/Api/Client/Internal/ServiceNowHttpRetry.cs", files);
		Assert.Contains("src/opsrotaplus/Notifications/Slack/OpsRotaPlusSlackServiceCollectionExtensions.cs", files);
		Assert.True(files.Count >= 500, $"The scan found only {files.Count} files.");
	}

	/// <summary>
	/// Control: the synthetic violating sample is reported, with the file, the line and the rule.
	/// </summary>
	/// <param name="call">The registration of the sample.</param>
	[Theory]
	[InlineData("services.AddHttpClient(name);")]
	[InlineData("services.AddHttpClient(\"orders\", client => client.BaseAddress = address);")]
	[InlineData("services.AddHttpClient<OrdersClient>();")]
	[InlineData("services.AddHttpClient<IOrders, OrdersClient>(client => { });")]
	[InlineData("services.AddRefitClient<IOrders>();")]
	[InlineData("services.AddRefitClient(typeof(IOrders));")]
	[InlineData("services.AddRefitGeneratedClient<IOrders>(settings).ConfigureHttpClient(client => { });")]
	[InlineData("services.AddKeyedRefitClient<IOrders>(\"orders\");")]
	[InlineData("services\r\n\t\t\t.AddHttpClient(\r\n\t\t\t\tname);")]
	public void Rule_ShouldReportANamedClientWithoutALoggingChoice(string call)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static class Sample\r\n{{\r\n\tpublic static void Add(IServiceCollection services, string name)\r\n\t{{\r\n\t\t{call}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.Scan([file], CredentialLoggingRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(SAMPLE_PATH, violation.File);
		// The call of the last sample starts on the line after the one it is written on
		Assert.InRange(violation.Line, 7, 8);
		Assert.Equal(CredentialLoggingRules.RULE, violation.Rule);
	}

	/// <summary>
	/// Control: either call anywhere in the file, on any builder, is a logging choice.
	/// </summary>
	/// <param name="choice">The call that makes the choice.</param>
	[Theory]
	[InlineData("services.AddHttpClient(name).UseCredentialSafeLogging();")]
	[InlineData("services.AddHttpClient(name).RemoveAllLoggers();")]
	[InlineData("CoreHttpServiceCollectionExtensions.ApplySafeLoggingOnce(services.AddHttpClient(name));")]
	[InlineData("IHttpClientBuilder builder = services.AddHttpClient(name); _ = builder.RemoveAllLoggers();")]
	[InlineData("services.AddHttpClient(name); services.AddHttpClient(\"other\").UseCredentialSafeLogging(includePath: false);")]
	public void Rule_ShouldAcceptAFileThatMakesALoggingChoice(string choice)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static class Sample\r\n{{\r\n\tpublic static void Add(IServiceCollection services, string name)\r\n\t{{\r\n\t\t{choice}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.Scan([file], CredentialLoggingRules.ScannedPaths);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: the parameterless registration, comments, documentation comments and strings are not findings, a mention of the
	/// logging call in a comment is not a choice, and files outside the scanned folders are not scanned.
	/// </summary>
	[Fact]
	public void Rule_ShouldIgnoreTheParameterlessCallAndProse()
	{
		// Arrange
		const string PARAMETERLESS = "namespace X;\r\ninternal static class S { static void A(IServiceCollection services) { services.AddHttpClient(); } }\r\n";
		const string PROSE = """
			namespace X;

			/// <summary>Example: <c>services.AddHttpClient("orders")</c>.</summary>
			internal static class S
			{
				// services.AddHttpClient(name) is only a comment, and so is UseCredentialSafeLogging.
				private const string TEXT = "services.AddHttpClient(name)";
			}
			""";
		const string MENTION_ONLY = """
			namespace X;

			internal static class S
			{
				// UseCredentialSafeLogging is applied below
				private static void A(IServiceCollection services) { services.AddHttpClient(name); }
			}
			""";
		CSharpSourceFile parameterless = CSharpSourceFile.Parse("src/foundation/Ui/Shell/Server/Parameterless.cs", PARAMETERLESS);
		CSharpSourceFile prose = CSharpSourceFile.Parse("src/foundation/Prose.cs", PROSE);
		CSharpSourceFile mention = CSharpSourceFile.Parse("src/foundation/Mention.cs", MENTION_ONLY);
		CSharpSourceFile outside = CSharpSourceFile.Parse("samples/Web/Outside.cs", MENTION_ONLY);

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.Scan([parameterless, prose, mention, outside], CredentialLoggingRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/foundation/Mention.cs", violation.File);
	}

	/// <summary>
	/// Reads and parses every C# file of the scanned folders.
	/// </summary>
	/// <param name="root">The absolute path of the repository root.</param>
	/// <returns>The parsed files, each once.</returns>
	private static List<CSharpSourceFile> LoadScannedFiles(string root) =>
	[
		.. BannedApiRules.EnumerateScanned(root, CredentialLoggingRules.ScannedPaths)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];
}
