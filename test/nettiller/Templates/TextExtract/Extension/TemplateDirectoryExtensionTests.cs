// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Extension.ConsumerCollections;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// Tests of a consumer that adds templates with a <see cref="TextExtractTemplateOptions.TemplateDirectory"/>: its entries override a bundled entry for the same platform and command, add entries the bundle lacks, and leave the other bundled entries working.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateDirectoryExtensionTests : IDisposable
{
	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private ServiceProvider HostWithModuleOverride()
	{
		string path = _directory.WriteCollection(MODULE_CATALOG, ModuleTemplates());
		return Host(options => options.TemplateDirectory = path);
	}

	/// <summary>An entry of the directory for a platform and a command that the bundle covers takes over: the consumer template produces the records.</summary>
	[Fact]
	public void TryParse_DirectoryEntryForABundledCommand_UsesTheTemplateOfTheDirectory()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["slot"]));
		Assert.Equal(["C9200L-24T-4G-E", "C9200L-24T-4G-E"], outcome.Records.Select(static record => record.Values["model"]));
		Assert.All(outcome.Records, static record => Assert.False(record.Values.ContainsKey("module")));
	}

	/// <summary>Without the directory the same command is read by the bundled template, which is what the override replaces.</summary>
	[Fact]
	public void TryParse_BundleOnly_UsesTheBundledTemplateForTheSameCommand()
	{
		// Arrange
		using ServiceProvider host = Host(null);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["module"]));
		Assert.All(outcome.Records, static record => Assert.False(record.Values.ContainsKey("slot")));
	}

	/// <summary>The override covers the commands that its own pattern covers, such as the short form written in the consumer catalog.</summary>
	[Fact]
	public void TryParse_ShortFormCoveredByTheOverridePattern_UsesTheTemplateOfTheDirectory()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, "sh module", ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.True(outcome.Records[0].Values.ContainsKey("slot"));
	}

	/// <summary>A command that the override pattern does not cover but the bundled pattern does is read by the bundled template: the override replaces only what its own entry matches.</summary>
	[Fact]
	public void TryParse_CommandOutsideTheOverridePattern_FallsThroughToTheBundledTemplate()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, "show mod", ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["module"]));
	}

	/// <summary>The provider of the container answers the overridden pair with the set of the directory and the other pair with the set of the bundle.</summary>
	[Fact]
	public void Find_OverriddenAndNotOverriddenPair_AnswerWithTheDirectoryAndWithTheBundle()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ITextExtractTemplateProvider provider = host.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? overridden = provider.Find(CISCO_PLATFORM, CISCO_MODULE_COMMAND);
		LibraryLookup? bundled = provider.Find(CISCO_PLATFORM, CISCO_POWER_COMMAND);

		// Assert
		Assert.Equal(MODULE_TEMPLATE_NAME, overridden!.Set!.Name);
		Assert.Equal(CISCO_POWER_TEMPLATE, bundled!.Set!.Name);
	}

	/// <summary>An entry for a platform and a command that the bundle lacks is added: the consumer command is parsed, and without the directory it has no template.</summary>
	[Fact]
	public void TryParse_DirectoryEntryTheBundleLacks_IsParsedAndWasNotFoundWithoutTheDirectory()
	{
		// Arrange
		string path = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		using ServiceProvider withDirectory = Host(options => options.TemplateDirectory = path);
		using ServiceProvider bundleOnly = Host(null);

		// Act
		ParseOutcome added = withDirectory.GetRequiredService<ICliOutputParser>().TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome without = bundleOnly.GetRequiredService<ICliOutputParser>().TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, added.Status);
		Assert.Equal(2, added.Records.Count);
		Assert.Equal(ParseStatus.TemplateNotFound, without.Status);
	}

	/// <summary>The bundled entries that the directory does not mention still work next to an override.</summary>
	[Fact]
	public void TryParse_OtherBundledEntry_StillWorksNextToTheOverride()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], outcome.Records.Select(static record => record.Values["ps"]));
	}

	/// <summary>A command that neither the override nor the bundle covers is still reported as having no template.</summary>
	[Fact]
	public void TryParse_UnknownCommandOfABundledPlatform_ReportsNoTemplate()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, "show nothing of the kind", "anything", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>A template of the directory is found by its name, whether or not a catalog entry uses it.</summary>
	[Fact]
	public void TryParse_NameOfATemplateOfTheDirectory_UsesThatTemplate()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", ModuleOutput(), templateName: MODULE_TEMPLATE_NAME, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["slot"]));
	}

	/// <summary>A bundled template is found by its name through a directory that does not have it: the lookup by name falls through to the bundle.</summary>
	[Fact]
	public void TryParse_NameOfABundledTemplate_FallsThroughToTheBundle()
	{
		// Arrange
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", PowerOutput(), templateName: CISCO_POWER_TEMPLATE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], outcome.Records.Select(static record => record.Values["ps"]));
	}

	/// <summary>A template of the directory with the name of a bundled template wins when the template is named: the directory is asked first.</summary>
	[Fact]
	public void TryParse_NameOfABundledTemplateThatTheDirectoryAlsoHas_UsesTheTemplateOfTheDirectory()
	{
		// Arrange
		_ = _directory.WriteCollection(EMPTY_CATALOG, new Dictionary<string, string> { [CISCO_POWER_TEMPLATE] = POWER_TEMPLATE });
		string path = _directory.FullPath;
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", PowerOutput(), templateName: CISCO_POWER_TEMPLATE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], outcome.Records.Select(static record => record.Values["supply"]));
		Assert.All(outcome.Records, static record => Assert.False(record.Values.ContainsKey("ps")));
	}

	/// <summary>A name that neither the directory nor the bundle has, or that is not a template name at all, is reported as having no template, and the error does not echo the name.</summary>
	/// <param name="name">The template name that is asked for.</param>
	[Theory]
	[InlineData("absent_template")]
	[InlineData("../absent")]
	[InlineData("..\\absent")]
	[InlineData("sub/absent")]
	public void TryParse_NameThatNoSourceHas_ReportsNoTemplateWithoutEchoingTheName(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		using ServiceProvider host = HostWithModuleOverride();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), templateName: name, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.DoesNotContain(name, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>With no pack added, a consumer directory is the whole collection, and a command that it lacks has no template.</summary>
	[Fact]
	public void TryParse_DirectoryAloneWithoutAPack_KnowsOnlyItsOwnCommands()
	{
		// Arrange
		string path = _directory.WriteCollection(MODULE_CATALOG, ModuleTemplates());
		using ServiceProvider host = Host(static _ => { }, options => options.TemplateDirectory = path);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome own = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome lacking = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, own.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, lacking.Status);
	}
}
