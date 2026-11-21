// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the acceptance chain of the template API: TextExtract and a second engine that a package outside NetTiller wrote are registered on one builder, in either order, and the one parser of the container routes each platform to the
/// engine that serves it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateEngineChainTests
{
	private const string OWNER = "Contoso.Templates";
	private const string CUSTOM_FORMAT = "custom-format";
	private const string CUSTOM_PLATFORM = "custom_os";

	private static ServiceCollection TextExtractThenCustom()
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("acme-pack", PLATFORM)).AddAristaTemplates(), static options => options.Providers.Add(Covering("a", FIRST_COMMAND)))
			.UseCustomEngineTemplates(CUSTOM_FORMAT, CUSTOM_PLATFORM);
		return services;
	}

	private static ServiceCollection CustomThenTextExtract()
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseCustomEngineTemplates(CUSTOM_FORMAT, CUSTOM_PLATFORM)
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("acme-pack", PLATFORM)).AddAristaTemplates(), static options => options.Providers.Add(Covering("a", FIRST_COMMAND)));
		return services;
	}

	/// <summary>
	/// Verifies the owner's acceptance chain: <c>UseTextExtractTemplates(a =&gt; a.AddPack(...)).UseCustomEngineTemplates(...)</c> compiles with a test engine, and both engines route by platform: the platform of the pack of a vendor and a platform of a pack go to
	/// TextExtract, the platform of the custom engine goes to it, and a platform that nobody claims is a missing template.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the custom engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheChain_RoutesEachPlatformToTheEngineThatServesIt(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = textExtractFirst ? TextExtractThenCustom() : CustomThenTextExtract();
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome vendorPack = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome packPlatform = parser.TryParse(PLATFORM, FIRST_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome custom = parser.TryParse(CUSTOM_PLATFORM, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome unclaimed = parser.TryParse("nobody_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, vendorPack.Status);
		Assert.Equal("a", LabelOf(packPlatform));
		Assert.Equal(CUSTOM_FORMAT, CustomTemplateEngine.AnswerOf(custom));
		Assert.Equal(ParseStatus.TemplateNotFound, unclaimed.Status);
		Assert.Null(unclaimed.Error);
	}

	/// <summary>Verifies that both engines are registered once each and that the container holds one parser, whatever the order.</summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the custom engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheChain_RegistersEachEngineOnce_AndOneParser(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = textExtractFirst ? TextExtractThenCustom() : CustomThenTextExtract();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["custom-format", "textextract"], provider.GetServices<TemplateEngineRegistration>().Select(static registration => registration.Format).Order(StringComparer.Ordinal));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
	}

	/// <summary>
	/// Verifies that a platform that TextExtract and a second engine both claim is reported once, as information on the template-engine seam under the owner of the core, with the platform as the key, in the owner's chain order (TextExtract
	/// first, then the second engine) and in the reverse order, and that the platforms of the engines that only one of them claims are not reported.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the second engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheChain_ReportsASharedPlatformOnce_WhicheverEngineIsRegisteredSecond(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (textExtractFirst)
		{
			_ = builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("acme-pack", PLATFORM)).AddAristaTemplates()).UseCustomEngineTemplates(CUSTOM_FORMAT, "arista_eos", CUSTOM_PLATFORM);
		}
		else
		{
			_ = builder.UseCustomEngineTemplates(CUSTOM_FORMAT, "arista_eos", CUSTOM_PLATFORM).UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("acme-pack", PLATFORM)).AddAristaTemplates());
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(
			new FeatureFinding("template-engine", "arista_eos", null, FeatureSeverity.Information, "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.", "GoldBull.NetTiller.Core"),
			Assert.Single(catalog.Findings, static finding => finding.Seam == "template-engine" && finding.Severity == FeatureSeverity.Information && finding.Owner == "GoldBull.NetTiller.Core"));
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>Verifies that the verb of TextExtract called twice beside a second engine registers each engine once and keeps the routing.</summary>
	[Fact]
	public void TheChain_WithARepeatedTextExtractCall_RegistersEachEngineOnce()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseCustomEngineTemplates(CUSTOM_FORMAT, CUSTOM_PLATFORM);
		for (int round = 0; round < 2; round++)
		{
			_ = builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("acme-pack", PLATFORM)), static options => options.Providers.Add(Covering("a", FIRST_COMMAND)));
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.Equal(["custom-format", "textextract"], provider.GetServices<TemplateEngineRegistration>().Select(static registration => registration.Format).Order(StringComparer.Ordinal));
		Assert.Equal("a", LabelOf(parser.TryParse(PLATFORM, FIRST_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal(CUSTOM_FORMAT, CustomTemplateEngine.AnswerOf(parser.TryParse(CUSTOM_PLATFORM, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
	}
}
