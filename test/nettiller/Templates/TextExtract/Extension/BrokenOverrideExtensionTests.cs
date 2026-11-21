// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Extension.ConsumerCollections;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// Tests of a consumer whose override is broken: a template with an error, a missing template file or a catalog with a syntax error is reported as a failed parse, and the bundled template is never used in its place.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BrokenOverrideExtensionTests : IDisposable
{
	private const string DEVICE_MARKER = "CONFIDENTIAL-LINE-OF-DEVICE-OUTPUT";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static string OutputWithMarker() => ModuleOutput() + "\n" + DEVICE_MARKER + "\n";

	private ServiceProvider HostWithBrokenDirectoryOverride()
	{
		string path = _directory.WriteCollection(MODULE_CATALOG, new Dictionary<string, string> { [MODULE_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		return Host(options => options.TemplateDirectory = path);
	}

	/// <summary>Control: the same output is parsed by the bundled template when there is no override, so a failure below can only come from the override.</summary>
	[Fact]
	public void TryParse_NoOverride_ParsesTheOutputWithTheBundledTemplate()
	{
		// Arrange
		using ServiceProvider host = Host(null);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>A template with an error in the directory makes the parse fail: no records, and the bundled template is not used.</summary>
	[Fact]
	public void TryParse_DirectoryTemplateWithAnError_ReportsFailedAndNotTheBundledTemplate()
	{
		// Arrange
		using ServiceProvider host = HostWithBrokenDirectoryOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
	}

	/// <summary>The error text names the diagnostic of a failed template lookup, and never a line of the device output or a path.</summary>
	[Fact]
	public void TryParse_DirectoryTemplateWithAnError_ErrorHoldsTheCodeAndNothingOfTheOutputOrThePath()
	{
		// Arrange
		using ServiceProvider host = HostWithBrokenDirectoryOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, OutputWithMarker(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains(DiagnosticCodes.TX2015, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_MARKER, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(_directory.FullPath, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The provider of the container returns the failed lookup of the override, not the lookup of the bundled entry behind it.</summary>
	[Fact]
	public void Find_DirectoryTemplateWithAnError_ReturnsTheFailedLookupAndNotTheBundledSet()
	{
		// Arrange
		using ServiceProvider host = HostWithBrokenDirectoryOverride();
		ITextExtractTemplateProvider provider = host.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? lookup = provider.Find(CISCO_PLATFORM, CISCO_MODULE_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Equal([MODULE_TEMPLATE_NAME], lookup.Entry.TemplateNames);
	}

	/// <summary>The other bundled commands are not affected by a broken override of one command.</summary>
	[Fact]
	public void TryParse_DirectoryTemplateWithAnError_LeavesTheOtherBundledCommandsWorking()
	{
		// Arrange
		using ServiceProvider host = HostWithBrokenDirectoryOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>A catalog entry whose template file is missing makes the parse fail as well, naming the unknown-template diagnostic.</summary>
	[Fact]
	public void TryParse_DirectoryEntryWithAMissingTemplateFile_ReportsFailedAndNotTheBundledTemplate()
	{
		// Arrange
		string path = _directory.WriteCollection(MODULE_CATALOG, new Dictionary<string, string>());
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Contains(DiagnosticCodes.TX2014, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A broken template of a provider of the list makes the parse fail, and the bundled template is not used.</summary>
	[Fact]
	public void TryParse_ProviderTemplateWithAnError_ReportsFailedAndNotTheBundledTemplate()
	{
		// Arrange
		LibraryTemplateProvider broken = Provider(MODULE_CATALOG, new Dictionary<string, string> { [MODULE_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		using ServiceProvider host = Host(options => options.Providers.Add(broken));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, OutputWithMarker(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Contains(DiagnosticCodes.TX2015, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_MARKER, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A broken override in a provider of the list is not replaced by a working one later in the list or by the bundle.</summary>
	[Fact]
	public void TryParse_BrokenProviderBeforeAWorkingOne_ReportsFailedAndDoesNotAskTheLaterProvider()
	{
		// Arrange
		LibraryTemplateProvider broken = Provider(MODULE_CATALOG, new Dictionary<string, string> { [MODULE_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		RecordingTemplateProvider working = new("working", ModuleProvider());
		using ServiceProvider host = Host(options =>
		{
			options.Providers.Add(broken);
			options.Providers.Add(working);
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(0, working.FindCount);
	}

	/// <summary>A broken directory override is not replaced by a working provider of the list either.</summary>
	[Fact]
	public void TryParse_BrokenDirectoryBeforeAWorkingProvider_ReportsFailed()
	{
		// Arrange
		string path = _directory.WriteCollection(MODULE_CATALOG, new Dictionary<string, string> { [MODULE_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		using ServiceProvider host = Host(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(ModuleProvider());
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>A broken template that is asked for by name fails the parse, and the bundled template of the same name is not used in its place.</summary>
	[Fact]
	public void TryParse_NamedDirectoryTemplateWithAnError_ReportsFailedAndNotTheBundledTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(EMPTY_CATALOG, new Dictionary<string, string> { [CISCO_POWER_TEMPLATE] = BROKEN_TEMPLATE });
		string path = _directory.FullPath;
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", PowerOutput(), templateName: CISCO_POWER_TEMPLATE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.DoesNotContain("PS1", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A catalog with a syntax error makes every lookup fail with the code of the problem, so the bundled templates do not silently take over; the message holds no path.</summary>
	[Fact]
	public void TryParse_DirectoryCatalogWithASyntaxError_ReportsFailedForEveryCommand()
	{
		// Arrange
		string path = _directory.WriteCollection(BROKEN_CATALOG, new Dictionary<string, string>());
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome module = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome power = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, module.Status);
		Assert.Equal(ParseStatus.Failed, power.Status);
		Assert.Contains(DiagnosticCodes.TX2010, module.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(_directory.FullPath, module.Error, StringComparison.Ordinal);
	}

	/// <summary>A directory without a catalog makes every lookup fail, and the message holds no path: the bundled templates do not silently take over.</summary>
	[Fact]
	public void TryParse_DirectoryWithoutACatalog_ReportsFailedForEveryCommand()
	{
		// Arrange
		string path = _directory.FullPath;
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome module = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome power = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, module.Status);
		Assert.Equal(ParseStatus.Failed, power.Status);
		Assert.DoesNotContain(_directory.FullPath, module.Error, StringComparison.Ordinal);
	}

	/// <summary>The structured chain reports a broken override as a failure, not as a missing template, so the caller can tell the two apart.</summary>
	[Fact]
	public void TryParse_ChainWithABrokenOverride_ReportsFailedAndNotNotFound()
	{
		// Arrange
		using ServiceProvider host = HostWithBrokenDirectoryOverride();
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Node);
	}
}
