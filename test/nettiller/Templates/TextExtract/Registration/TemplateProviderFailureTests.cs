// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of a provider that was added with <c>AddTemplateProvider</c> and fails: the parse is <see cref="ParseStatus.Failed"/> and nothing is thrown, so a failing source never fails a session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateProviderFailureTests
{
	private const string FIXED_TEXT = "The template source could not be used.";
	private const string SECRET = "secret-path-of-the-package";

	/// <summary>A provider whose source cannot be read is a failed parse with the fixed text, not an exception, and the text of the exception does not leak.</summary>
	[Fact]
	public void TryParse_AddedProviderThatThrows_IsAFailedParse()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates()).AddTemplateProvider(new ThrowingTemplateProvider(new IOException(SECRET)));
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(FIXED_TEXT, outcome.Error);
		Assert.Empty(outcome.Records);
	}

	/// <summary>The structured chain of NetTiller reports the failing provider as a failed parse as well: the session goes on.</summary>
	[Fact]
	public void Chain_AddedProviderThatThrows_IsAFailedParse()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates()).AddTemplateProvider(new ThrowingTemplateProvider(new InvalidOperationException(SECRET)));
		using ServiceProvider provider = Build(services);
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
	}

	/// <summary>A provider that has an entry whose template is broken decides: the parse fails and the template of the pack is not used in its place.</summary>
	[Fact]
	public void TryParse_AddedProviderWithABrokenTemplate_IsFailedAndNotReplacedByThePack()
	{
		// Arrange
		LibraryTemplateProvider broken = Provider(
			Catalog((ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, "broken_module")),
			new Dictionary<string, string> { ["broken_module"] = BROKEN_TEMPLATE });
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates()).AddTemplateProvider(broken);
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>A failing provider of a keyed domain fails that domain only: the default domain still parses with the pack.</summary>
	[Fact]
	public void TryParse_AddedProviderThatThrowsInAKeyedDomain_LeavesTheDefaultDomainWorking()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates());
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(new ThrowingTemplateProvider(new IOException(SECRET)));
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome inLab = ParserOf(provider, LAB).TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome inDefault = ParserOf(provider, null).TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, inLab.Status);
		Assert.Equal(ParseStatus.Parsed, inDefault.Status);
	}
}
