// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>AddTemplateProvider</c> on the default builder: the arguments, the order of the sources (directory, providers of the host, providers that were added, packs), a registration with no source,
/// and a provider that is added once however often it is added.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateProviderCompositionTests : IDisposable
{
	private const string THIRD_COMMAND = "show three";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static RecordingTemplateProvider Recording(string label, ConcurrentQueue<string> log) => new(label, new EmptyTemplateProvider(), log);

	#region Arguments

	/// <summary>A provider cannot be added to a builder that is <see langword="null"/>.</summary>
	[Fact]
	public void AddTemplateProvider_NullBuilder_Throws()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddTemplateProvider(new EmptyTemplateProvider()));
	}

	/// <summary>A type cannot be added to a builder that is <see langword="null"/>.</summary>
	[Fact]
	public void AddTemplateProviderOfT_NullBuilder_Throws()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddTemplateProvider<AlphaTemplateProvider>());
	}

	/// <summary>A provider that is <see langword="null"/> is refused.</summary>
	[Fact]
	public void AddTemplateProvider_NullProvider_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddTemplateProvider((ITextExtractTemplateProvider)null!));
	}

	/// <summary>Both overloads return the builder, for chaining.</summary>
	[Fact]
	public void AddTemplateProvider_Both_ReturnTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder afterInstance = builder.AddTemplateProvider(new EmptyTemplateProvider());
		INetTillerBuilder afterType = builder.AddTemplateProvider<AlphaTemplateProvider>();

		// Assert
		Assert.Same(builder, afterInstance);
		Assert.Same(builder, afterType);
	}

	#endregion

	#region Order of the sources

	/// <summary>Providers that were added are asked in the order they were added: the first provider with an entry decides.</summary>
	[Fact]
	public void AddTemplateProvider_TwoProvidersForTheSameCommand_TheFirstAddedDecides()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { })
			.AddTemplateProvider(Covering("first", FIRST_COMMAND))
			.AddTemplateProvider(Covering("second", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome outcome = Parse(provider.GetRequiredService<ICliOutputParser>(), FIRST_COMMAND);

		// Assert
		Assert.Equal("first", LabelOf(outcome));
	}

	/// <summary>Two providers of the same runtime type are both kept: the instances are told apart by identity, so the commands of the second are not lost.</summary>
	[Fact]
	public void AddTemplateProvider_TwoInstancesOfOneType_KeepsTheCommandsOfBoth()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { })
			.AddTemplateProvider(Covering("left", FIRST_COMMAND))
			.AddTemplateProvider(Covering("right", SECOND_COMMAND));
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome first = Parse(parser, FIRST_COMMAND);
		ParseOutcome second = Parse(parser, SECOND_COMMAND);

		// Assert
		Assert.Equal("left", LabelOf(first));
		Assert.Equal("right", LabelOf(second));
	}

	/// <summary>The order is the directory, the providers of the host and the providers that were added: each command is decided by the first source that covers it.</summary>
	[Fact]
	public void AddTemplateProvider_WithADirectoryAndHostProviders_IsAskedAfterThemBothInOrder()
	{
		// Arrange
		string directory = _directory.WriteCollection(Catalog((PLATFORM, FIRST_COMMAND, "dir_show_one")), new Dictionary<string, string> { ["dir_show_one"] = Identified("DIR") });
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { }, options =>
			{
				options.TemplateDirectory = directory;
				options.Providers.Add(Covering("host", FIRST_COMMAND, SECOND_COMMAND));
			})
			.AddTemplateProvider(Covering("package", FIRST_COMMAND, SECOND_COMMAND, THIRD_COMMAND));
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome first = Parse(parser, FIRST_COMMAND);
		ParseOutcome second = Parse(parser, SECOND_COMMAND);
		ParseOutcome third = Parse(parser, THIRD_COMMAND);

		// Assert
		Assert.Equal("dir", LabelOf(first));
		Assert.Equal("host", LabelOf(second));
		Assert.Equal("package", LabelOf(third));
	}

	/// <summary>The providers of the host are asked before the providers that were added, and the packs after them.</summary>
	[Fact]
	public void AddTemplateProvider_AfterHostProviders_IsAskedBeforeThePacks()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static templates => templates.AddAristaTemplates(), options => options.Providers.Add(Recording("host", log)))
			.AddTemplateProvider(Recording("first", log))
			.AddTemplateProvider(Recording("second", log));
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["host", "first", "second"], log);
	}

	/// <summary>A provider that was added covers a command of a pack: it takes the command over, because the packs are asked after the providers.</summary>
	[Fact]
	public void AddTemplateProvider_ForACommandOfAPack_WinsOverThePack()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static templates => templates.AddAristaTemplates())
			.AddTemplateProvider(Identifying("package", ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("package", LabelOf(outcome));
	}

	/// <summary>The providers of the host stay ahead of the providers that were added, also when the provider was added before the call that selects the sources.</summary>
	[Fact]
	public void AddTemplateProvider_BeforeUseTextExtractTemplates_StillComesAfterTheHostProviders()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.AddTemplateProvider(Covering("package", FIRST_COMMAND, SECOND_COMMAND))
			.UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(Covering("host", FIRST_COMMAND)));
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome first = Parse(parser, FIRST_COMMAND);
		ParseOutcome second = Parse(parser, SECOND_COMMAND);

		// Assert
		Assert.Equal("host", LabelOf(first));
		Assert.Equal("package", LabelOf(second));
	}

	/// <summary>With no pack the providers that were added are the last source: a command of a vendor pack that was not added is not found.</summary>
	[Fact]
	public void AddTemplateProvider_WithNoPack_IsTheLastSource()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(new EmptyTemplateProvider()))
			.AddTemplateProvider(Covering("package", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome added = Parse(parser, FIRST_COMMAND);
		ParseOutcome ofAPack = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("package", LabelOf(added));
		Assert.Equal(ParseStatus.TemplateNotFound, ofAPack.Status);
	}

	/// <summary>The call that selects the sources accepts a registration with no source when a provider was added before it: the added provider is then the only source, whatever the order of the calls.</summary>
	[Fact]
	public void UseTextExtractTemplates_NoSourceButAProviderWasAddedBefore_TheAddedProviderIsTheOnlySource()
	{
		// Arrange
		ServiceCollection services = [];
		LibraryTemplateProvider added = Covering("package", FIRST_COMMAND);
		_ = services.AddNetTillerWithDefaultDrivers().AddTemplateProvider(added).UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = Build(services);

		// Act
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.Same(added, resolved);
		Assert.Equal("package", LabelOf(Parse(provider.GetRequiredService<ICliOutputParser>(), FIRST_COMMAND)));
	}

	/// <summary>A template directory that does not exist still fails when the provider is first resolved, with providers that were added in the composition.</summary>
	[Fact]
	public void AddTemplateProvider_WithAMissingDirectory_FailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { }, static options => options.TemplateDirectory = "a-directory-that-does-not-exist")
			.AddTemplateProvider(Covering("package", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act & Assert
		_ = Assert.Throws<DirectoryNotFoundException>(() => provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>The registered provider is resolved once: the parser and a consumer share one composition.</summary>
	[Fact]
	public void AddTemplateProvider_ResolvedTwice_IsOneComposition()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider(Covering("package", FIRST_COMMAND)).AddTemplateProvider(Covering("other", SECOND_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		ITextExtractTemplateProvider first = provider.GetRequiredService<ITextExtractTemplateProvider>();
		ITextExtractTemplateProvider second = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.IsType<CompositeTemplateProvider>(first);
		Assert.Same(first, second);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
	}

	#endregion

	#region A provider is added once

	/// <summary>The same type added twice is composed once.</summary>
	[Fact]
	public void AddTemplateProviderOfT_SameTypeTwice_IsAskedOnce()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>().AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		ParseOutcome outcome = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
	}

	/// <summary>The same type added through two builders of the default domain is composed once.</summary>
	[Fact]
	public void AddTemplateProviderOfT_SameTypeFromTwoBuilders_IsAskedOnce()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>();
		_ = services.AddNetTiller().AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
	}

	/// <summary>Different types are all composed, in the order they were added.</summary>
	[Fact]
	public void AddTemplateProviderOfT_TwoTypes_AreAskedInOrder()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<BetaTemplateProvider>().AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([BetaTemplateProvider.LABEL, AlphaTemplateProvider.LABEL], log);
	}

	/// <summary>The same instance added twice is composed once.</summary>
	[Fact]
	public void AddTemplateProvider_SameInstanceTwice_IsAskedOnce()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider once = Recording("once", log);
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider(once).AddTemplateProvider(once);
		using ServiceProvider provider = Build(services);

		// Act
		_ = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal(1, once.FindCount);
		Assert.Equal(["once"], log);
	}

	#endregion
}
