// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>AddTemplateProvider</c> without <c>UseTextExtractTemplates</c> (the registration fails at resolution with a fixed message and registers no default), of the validation of the template directory at the start
/// of the host and its reload, and of the overload that takes a type, which the container creates.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateProviderStartupTests
{
	// The fixed text of the failure of a provider that is resolved without the call that selects the sources, written out here so that a change of the wording is a deliberate change of this test.
	private const string MISSING_SOURCES = "A template provider was added with AddTemplateProvider, but UseTextExtractTemplates was not called for this registration, so there are no template sources to add it to. Call UseTextExtractTemplates as well.";

	private static InvalidOperationException ResolutionFailure(Action resolve) => Assert.Throws<InvalidOperationException>(resolve);

	#region Without UseTextExtractTemplates

	/// <summary>With no call that selects the sources the verb registers no parser, and it states that a template engine is required: the options of NetTiller fail their validation with the fixed text of the requirement, which names no provider.</summary>
	[Fact]
	public void AddTemplateProvider_WithoutUseTextExtractTemplates_RegistersNoParser_AndTheRequirementFailsTheOptions()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider(Covering("secret-provider", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Null(provider.GetService<ICliOutputParser>());
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
		Assert.Equal(
			"The NetTiller feature 'textextract' of the seam 'template-engine' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.",
			Assert.Single(failure.Failures));
		Assert.DoesNotContain("secret-provider", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>The provider cannot be resolved either: no default template provider is registered implicitly.</summary>
	[Fact]
	public void AddTemplateProvider_WithoutUseTextExtractTemplates_ProviderFailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, new ConcurrentQueue<string>());

		// Act
		InvalidOperationException failure = ResolutionFailure(() => provider.GetRequiredService<ITextExtractTemplateProvider>());

		// Assert
		Assert.Equal(MISSING_SOURCES, failure.Message);
	}

	/// <summary>The client of the domain cannot be created either, because its options fail the requirement, so the mistake shows up when NetTiller is first used and not as a silent lack of parsing.</summary>
	[Fact]
	public void AddTemplateProvider_WithoutUseTextExtractTemplates_ClientFailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Username = "u").AddTemplateProvider(Covering("package", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Contains("'textextract' of the seam 'template-engine' is required", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A keyed domain that adds a provider without the call that selects the sources fails at resolution of its parser, with the same message.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedWithoutUseTextExtractTemplates_ParserFailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).AddTemplateProvider(Covering("package", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = ResolutionFailure(() => provider.GetKeyedService<ICliOutputParser>(LAB));

		// Assert
		Assert.Equal(MISSING_SOURCES, failure.Message);
	}

	/// <summary>
	/// A provider added through a builder with a service key states the requirement as well: with no engine verb the options of that domain fail their validation with the fixed text of the requirement, and the key of the domain does not
	/// change the text.
	/// </summary>
	[Fact]
	public void AddTemplateProvider_KeyedWithoutUseTextExtractTemplates_TheRequirementFailsTheOptionsOfTheDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).AddTemplateProvider(Covering("secret-provider", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(LAB));

		// Assert
		Assert.Equal(
			"The NetTiller feature 'textextract' of the seam 'template-engine' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.",
			Assert.Single(failure.Failures));
		Assert.DoesNotContain("secret-provider", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>The failure ends as soon as the sources are selected, whatever the order of the two calls: nothing was decided in the meantime.</summary>
	[Fact]
	public void UseTextExtractTemplates_AfterAddTemplateProvider_ResolvesAndParses()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider(Covering("package", FIRST_COMMAND));
		_ = builder.UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome outcome = Parse(provider.GetRequiredService<ICliOutputParser>(), FIRST_COMMAND);

		// Assert
		Assert.Equal("package", LabelOf(outcome));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
	}

	/// <summary>A parser of the host replaces the one that cannot be resolved: <c>UseOutputParser</c> after <c>AddTemplateProvider</c> needs no template sources.</summary>
	[Fact]
	public void UseOutputParser_AfterAddTemplateProviderAlone_ResolvesTheHostParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider(Covering("package", FIRST_COMMAND)).UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = Build(services);

		// Act
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(parser);
	}

	/// <summary>A parser that the host registered before <c>AddTemplateProvider</c> is kept.</summary>
	[Fact]
	public void AddTemplateProvider_ParserRegisteredFirst_KeepsThatParser()
	{
		// Arrange
		ServiceCollection services = [];
		ReplacementCliOutputParser mine = new();
		services.AddSingleton<ICliOutputParser>(mine);
		_ = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider(Covering("package", FIRST_COMMAND)).UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.Same(mine, provider.GetRequiredService<ICliOutputParser>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
	}

	#endregion

	#region Validation of the template directory at the start of the host

	private const string WIDGET_FILE = SampleTemplates.WIDGET_TEMPLATE_NAME + ".textextract";

	private static readonly Dictionary<string, string> _brokenWidgets = new() { [SampleTemplates.WIDGET_TEMPLATE_NAME] = SampleTemplates.BROKEN_TEMPLATE };

	private static readonly Dictionary<string, string> _widgets = new() { [SampleTemplates.WIDGET_TEMPLATE_NAME] = SampleTemplates.WIDGET_TEMPLATE };

	private static ServiceProvider HostOf(string? directory, bool validateOnStart = true, TimeSpan? matchTimeout = null)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(
			static _ => { },
			options =>
			{
				options.TemplateDirectory = directory;
				options.ValidateOnStart = validateOnStart;
				options.MatchTimeout = matchTimeout;
			});
		return services.BuildServiceProvider();
	}

	// The check that a Generic Host runs before it starts its services.
	private static void Start(IServiceProvider provider) => provider.GetRequiredService<IStartupValidator>().Validate();

	private static ParseOutcome ParseWidgets(IServiceProvider provider) =>
		provider.GetRequiredService<ICliOutputParser>().TryParse(SampleTemplates.WIDGET_PLATFORM, SampleTemplates.WIDGET_COMMAND, SampleTemplates.Lf(SampleTemplates.WIDGET_OUTPUT));

	/// <summary>Validation at start is off unless the host asks for it.</summary>
	[Fact]
	public void ValidateOnStart_Default_IsFalse() => Assert.False(new TextExtractTemplateOptions().ValidateOnStart);

	/// <summary>A template with errors fails the start with its file name, code and position.</summary>
	[Fact]
	public void ValidateOnStart_TemplateWithErrors_FailsTheStartNamingFileCodeAndPosition()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		using ServiceProvider provider = HostOf(directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _brokenWidgets));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		Assert.Equal("The templates of the template directory have errors: acme_show_widgets.textextract: TX0204 NoStates at 1:1.", Assert.Single(failure.Failures));
	}

	/// <summary>The failure of the start holds neither text of the template nor the path of the directory.</summary>
	[Fact]
	public void ValidateOnStart_TemplateWithErrors_FailureHoldsNeitherTemplateTextNorPath()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		string folder = directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, new Dictionary<string, string> { [SampleTemplates.WIDGET_TEMPLATE_NAME] = "textextract 1\n\nfield NAME `SECRETTEXT(`\n\nstate Start\n\tmatch `{{NAME}}` then emit\n" });
		using ServiceProvider provider = HostOf(folder);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		Assert.Contains("TX0309 InvalidFieldPattern", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRETTEXT", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(directory.FullPath, failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>A catalog with errors fails the start with the name of the catalog file.</summary>
	[Fact]
	public void ValidateOnStart_CatalogWithErrors_FailsTheStartNamingTheCatalogFile()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		using ServiceProvider provider = HostOf(directory.WriteCollection(SampleTemplates.BROKEN_CATALOG, _widgets));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		Assert.Equal("The template catalog of the template directory has errors: index.textextract-catalog: TX2010 CatalogMissingHeader at 1:1.", Assert.Single(failure.Failures));
	}

	/// <summary>A directory that does not exist fails the start with a fixed text that holds no path.</summary>
	[Fact]
	public void ValidateOnStart_MissingDirectory_FailsTheStartWithAFixedText()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		using ServiceProvider provider = HostOf(Path.Combine(directory.FullPath, "absent"));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		Assert.Equal("The template directory does not exist.", Assert.Single(failure.Failures));
	}

	/// <summary>A valid directory lets the host start, and the templates that were validated are the ones served: the directory can go afterwards.</summary>
	[Fact]
	public void ValidateOnStart_ValidDirectory_StartsAndServesWhatItRead()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		string folder = directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _widgets, "templates");
		using ServiceProvider provider = HostOf(folder);

		// Act
		Start(provider);
		Directory.Delete(folder, recursive: true);
		ParseOutcome outcome = ParseWidgets(provider);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>The validation reads the templates with the template options of the registration, and with them the directory provider of the container is made.</summary>
	[Fact]
	public void ValidateOnStart_ConfiguredMatchTimeout_IsTheTimeoutOfTheDirectoryProvider()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		using ServiceProvider provider = HostOf(directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _widgets), matchTimeout: TimeSpan.FromSeconds(7));

		// Act
		Start(provider);
		DirectoryTemplateProvider templates = Assert.IsType<DirectoryTemplateProvider>(provider.GetRequiredService<ITextExtractTemplateProvider>());

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(7), templates.Options.MatchTimeout);
	}

	/// <summary>Without the option a broken directory lets the host start; the lookup reports it later.</summary>
	[Fact]
	public void ValidateOnStart_Off_BrokenDirectory_Starts()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		using ServiceProvider provider = HostOf(directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _brokenWidgets), validateOnStart: false);

		// Act
		Exception? thrown = Record.Exception(() => Start(provider));

		// Assert
		Assert.Null(thrown);
		Assert.Equal(ParseStatus.Failed, ParseWidgets(provider).Status);
	}

	/// <summary>With no template directory the option has no effect.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	public void ValidateOnStart_WithoutADirectory_HasNoEffect(string? directory)
	{
		// Arrange
		using ServiceProvider provider = HostOf(directory);

		// Act
		Exception? thrown = Record.Exception(() => Start(provider));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>A later call replaces the options as a whole: without the option on it, nothing of the earlier call is validated.</summary>
	[Fact]
	public void ValidateOnStart_LaterCallWithoutIt_ValidatesNothing()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		string folder = directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _brokenWidgets);
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { }, options =>
			{
				options.TemplateDirectory = folder;
				options.ValidateOnStart = true;
			})
			.UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = folder);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? thrown = Record.Exception(() => Start(provider));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>Two calls that ask for the validation check once, and the failure is reported once.</summary>
	[Fact]
	public void ValidateOnStart_TwoCalls_ReportsTheFailureOnce()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		string folder = directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _brokenWidgets);
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		for (int call = 0; call < 2; call++)
		{
			_ = builder.UseTextExtractTemplates(static _ => { }, options =>
			{
				options.TemplateDirectory = folder;
				options.ValidateOnStart = true;
			});
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		_ = Assert.Single(failure.Failures);
	}

	/// <summary>A host that added a directory provider of its own reloads it on demand, and the parser of the container reads with the reloaded templates.</summary>
	[Fact]
	public void Reload_OfADirectoryProviderThatTheHostAdded_ReachesTheParser()
	{
		// Arrange
		using TemporaryTemplateDirectory directory = new();
		DirectoryTemplateProvider templates = new(directory.WriteCollection(SampleTemplates.WIDGET_CATALOG, _widgets));
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(templates));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(2, ParseWidgets(provider).Records.Count);
		_ = directory.WriteText(WIDGET_FILE, SampleTemplates.Identified("OTHER"));

		// Act
		templates.Reload();
		ParseOutcome outcome = ParseWidgets(provider);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["other"], Assert.Single(outcome.Records.Take(1)).Values.Keys);
	}

	#endregion

	#region The overload that takes a type

	/// <summary>The container creates the type, with the services of the container, and the provider is asked.</summary>
	[Fact]
	public void AddTemplateProviderOfT_TypeWithADependency_IsCreatedByTheContainer()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
		Assert.Same(provider.GetRequiredService<AlphaTemplateProvider>(), provider.GetRequiredService<AlphaTemplateProvider>());
	}

	/// <summary>A type added to the default domain and to a keyed domain is one instance of the container, shared by the domains.</summary>
	[Fact]
	public void AddTemplateProviderOfT_InTwoDomains_IsOneInstance()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider<AlphaTemplateProvider>();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>();
		_ = services.AddNetTiller(serviceKey: OTHER).AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(ParserOf(provider, LAB), UNKNOWN_COMMAND);
		_ = Parse(ParserOf(provider, OTHER), UNKNOWN_COMMAND);
		_ = Parse(ParserOf(provider, null), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL, AlphaTemplateProvider.LABEL, AlphaTemplateProvider.LABEL], log);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(AlphaTemplateProvider));
	}

	/// <summary>A type that the container cannot create fails when the provider is resolved, with the message of the container, which names the type and the constructor.</summary>
	[Fact]
	public void AddTemplateProviderOfT_TypeWithoutAPublicConstructor_FailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<UnconstructableTemplateProvider>();
		using ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = ResolutionFailure(() => provider.GetRequiredService<ITextExtractTemplateProvider>());

		// Assert
		Assert.Contains(nameof(UnconstructableTemplateProvider), failure.Message, StringComparison.Ordinal);
		Assert.Contains("constructor", failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>A type whose dependency is not registered fails at resolution too, and the registration itself did not throw.</summary>
	[Fact]
	public void AddTemplateProviderOfT_TypeWithAMissingDependency_FailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = ResolutionFailure(() => provider.GetRequiredService<ITextExtractTemplateProvider>());

		// Assert
		Assert.Contains(nameof(AlphaTemplateProvider), failure.Message, StringComparison.Ordinal);
	}

	#endregion
}
