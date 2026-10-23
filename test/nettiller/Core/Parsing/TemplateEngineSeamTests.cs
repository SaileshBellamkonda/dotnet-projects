// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the template-engine seam as an engine uses it: the seam is exclusive for each key and the key is the format of the engine, so engines of different formats stand side by side, a second selection of a format replaces the
/// first and says so (information inside one builder, a problem across two builders), and only the problem fails the start of a host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateEngineSeamTests
{
	private const string OWNER = "Contoso.Engine";

	private const string OTHER_OWNER = "Fabrikam.Engine";

	private const string LAB = "lab";

	private const string SEAM = "template-engine";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// What an engine verb does: it registers the engine through the registration and selects its format on the seam for the whole container, the way the verb of TextExtract does.
	private static void UseEngine(IServiceCollection services, string? domain, string owner, string format, string platform)
	{
		TestTemplatesBuilder builder = new(services, domain, format);
		new TemplateEngineRegistration(format, [platform], owner, _ => new NamedParser(format)).AddTo(builder, []);
		FeatureOperations.Select(builder, owner, FeatureSeams.TEMPLATE_ENGINE, format, FeatureScope.Container);
	}

	private static ServiceCollection Container(Action<IServiceCollection> engines)
	{
		ServiceCollection container = [];
		_ = container.AddNetTiller();
		engines(container);
		return container;
	}

	private static FeatureFinding[] SeamFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM)];

	/// <summary>
	/// Verifies that the seam is exclusive for each key: engines of different formats are all in force, are all registered, route their own platforms, and leave nothing in the log.
	/// </summary>
	[Fact]
	public void EnginesOfDifferentFormats_StandSideBySide()
	{
		// Arrange
		ServiceCollection services = Container(static target =>
		{
			UseEngine(target, null, OWNER, "alpha-format", "alpha_os");
			UseEngine(target, null, OWNER, "beta-format", "beta_os");
		});

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.Equal(SeamKind.ExclusivePerKey, catalog.KindOf(SEAM));
		Assert.Equal(["alpha-format", "beta-format"], catalog.Effective.Where(static record => record.Seam == SEAM).Select(static record => record.Key));
		Assert.Empty(catalog.Findings);
		Assert.Equal(["alpha-format", "beta-format"], provider.GetServices<TemplateEngineRegistration>().Select(static registration => registration.Format));
		Assert.Equal("alpha-format", Assert.Single(parser.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
		Assert.Equal("beta-format", Assert.Single(parser.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
	}

	/// <summary>
	/// Verifies that a second selection of one format by the same builder replaces the first, and is information: of the same package, and of another package. The seam holds one engine of the format.
	/// </summary>
	/// <param name="secondOwner">The package of the second engine.</param>
	/// <param name="text">The text of the information.</param>
	[Theory]
	[InlineData(OWNER, "The selection replaced an earlier selection of the same builder.")]
	[InlineData(OTHER_OWNER, "The selection replaced an earlier selection of the same builder that another package made.")]
	public void TwoEnginesOfOneFormat_InOneBuilder_AreInformation(string secondOwner, string text)
	{
		// Arrange
		ServiceCollection services = Container(target =>
		{
			UseEngine(target, null, OWNER, "alpha-format", "alpha_os");
			UseEngine(target, null, secondOwner, "alpha-format", "alpha_two_os");
		});

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, "alpha-format", null, FeatureSeverity.Information, text, secondOwner), Assert.Single(SeamFindings(provider)));
		Assert.Equal(secondOwner, Assert.Single(catalog.Effective, static record => record.Seam == SEAM).Owner);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a second selection of one format from another builder (the container selection of a keyed domain after the default one) is a problem, and that it fails the start of a host with the message of the problem, while the
	/// replacement inside one builder starts the host.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task TwoEnginesOfOneFormat_FromTwoBuilders_AreAProblemThatFailsTheStart()
	{
		// Arrange
		using IHost problem = Host.CreateDefaultBuilder().ConfigureServices(static (context, services) =>
		{
			_ = services.AddNetTiller();
			UseEngine(services, null, OWNER, "alpha-format", "alpha_os");
			UseEngine(services, LAB, OWNER, "alpha-format", "alpha_two_os");
		}).Build();
		using IHost information = Host.CreateDefaultBuilder().ConfigureServices(static (context, services) =>
		{
			_ = services.AddNetTiller();
			UseEngine(services, null, OWNER, "alpha-format", "alpha_os");
			UseEngine(services, null, OWNER, "alpha-format", "alpha_two_os");
		}).Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await problem.StartAsync(Ct));
		await information.StartAsync(Ct);
		await information.StopAsync(Ct);

		// Assert
		Assert.Equal(
			["NetTiller feature problem on the seam 'template-engine' (key 'alpha-format'): The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only."],
			failure.Failures);
		Assert.Equal(FeatureSeverity.Information, Assert.Single(information.Services.GetRequiredService<FeatureCatalog>().Findings).Severity);
	}
}
