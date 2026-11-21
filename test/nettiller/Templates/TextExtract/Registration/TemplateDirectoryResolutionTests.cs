// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of when the template directory is looked at: not when the services are registered or the container is built, but when the provider is first created, which is when it is first resolved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateDirectoryResolutionTests : IDisposable
{
	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private string Missing() => Path.Combine(_directory.FullPath, "absent");

	/// <summary>A directory that does not exist does not fail the registration.</summary>
	[Fact]
	public void UseTextExtractTemplates_MissingDirectory_DoesNotThrow()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		string missing = Missing();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = missing);

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>A directory that does not exist does not fail the building of the container, not even with validation on build.</summary>
	[Fact]
	public void BuildServiceProvider_MissingDirectory_DoesNotThrow()
	{
		// Arrange
		ServiceCollection services = [];
		string missing = Missing();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = missing);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Assert
		Assert.NotNull(provider);
	}

	/// <summary>Resolving the template provider fails with a directory-not-found exception.</summary>
	[Fact]
	public void GetService_TemplateProviderOfAMissingDirectory_ThrowsDirectoryNotFoundException()
	{
		// Arrange
		ServiceCollection services = [];
		string missing = Missing();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = missing);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act & Assert
		_ = Assert.Throws<DirectoryNotFoundException>(provider.GetRequiredService<ITextExtractTemplateProvider>);
	}

	/// <summary>Resolving the provider fails with a directory-not-found exception, and so does the first parse, because the parser of the engine is created over the provider when a platform is first parsed; resolving the parser of the container does not.</summary>
	[Fact]
	public void GetService_ProviderOfAMissingDirectory_ThrowsDirectoryNotFoundException_AndSoDoesTheFirstParse()
	{
		// Arrange
		ServiceCollection services = [];
		string missing = Missing();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = missing);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		_ = Assert.Throws<DirectoryNotFoundException>(provider.GetRequiredService<ITextExtractTemplateProvider>);
		_ = Assert.Throws<DirectoryNotFoundException>(() => parser.TryParse("cisco_ios", "show version", "output", cancellationToken: TestContext.Current.CancellationToken));
	}

	/// <summary>The directory is first looked at when the provider is created: one that is created after the registration and before the first resolution is found.</summary>
	[Fact]
	public void GetService_DirectoryCreatedAfterTheRegistration_IsFound()
	{
		// Arrange
		ServiceCollection services = [];
		string later = Path.Combine(_directory.FullPath, "later");
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = later);
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE }, "later");

		// Act
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>A directory that exists is accepted although it holds no catalog yet: the files are read lazily, on the first lookup.</summary>
	[Fact]
	public void GetService_EmptyDirectory_ResolvesTheProvider()
	{
		// Arrange
		ServiceCollection services = [];
		string path = _directory.FullPath;
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = path);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.IsType<DirectoryTemplateProvider>(resolved);
	}

	/// <summary>A missing directory also fails when the directory is one of several sources, because the composite creates it with the others.</summary>
	[Fact]
	public void GetService_MissingDirectoryNextToAProvider_ThrowsDirectoryNotFoundException()
	{
		// Arrange
		ServiceCollection services = [];
		string missing = Missing();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options =>
		{
			options.TemplateDirectory = missing;
			options.Providers.Add(new EmptyTemplateProvider());
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act & Assert
		_ = Assert.Throws<DirectoryNotFoundException>(provider.GetRequiredService<ITextExtractTemplateProvider>);
	}
}
