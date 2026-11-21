// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of what a container owns when several containers are built from one service collection: the directory provider, with the cache it holds, belongs to the container that resolved it, while the
/// domains of one container share it; a registration with no source gives each container a provider of its own that holds nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateContainerLifetimeTests : IDisposable
{
	private const string LAB_PLATFORM = "lab_os";

	private const string FIRST_COMMAND = "show one";

	private const string SECOND_COMMAND = "show two";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private string WriteDirectory(string command)
	{
		string name = IdentifyingName("dir", command);
		return _directory.WriteCollection(Catalog((LAB_PLATFORM, command, name)), new Dictionary<string, string>(StringComparer.Ordinal) { [name] = Identified("DIR") });
	}

	private static ServiceCollection DirectoryOnly(string path)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = path);
		return services;
	}

	/// <summary>Two containers built from one service collection each get a directory provider of their own, so a container that is built later does not inherit the cache of an earlier one.</summary>
	[Fact]
	public void Provider_TwoContainersFromOneCollection_AreTwoDirectoryProviders()
	{
		// Arrange
		ServiceCollection services = DirectoryOnly(WriteDirectory(FIRST_COMMAND));
		using ServiceProvider first = services.BuildServiceProvider();
		using ServiceProvider second = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider inFirst = first.GetRequiredService<ITextExtractTemplateProvider>();
		ITextExtractTemplateProvider inSecond = second.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.IsType<DirectoryTemplateProvider>(inFirst);
		Assert.IsType<DirectoryTemplateProvider>(inSecond);
		Assert.NotSame(inFirst, inSecond);
	}

	/// <summary>Two containers built from one service collection that selects no source each get a provider of their own, and both hold nothing.</summary>
	[Fact]
	public void Provider_TwoContainersFromOneCollectionWithNoSource_AreTwoProvidersThatHoldNothing()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider first = services.BuildServiceProvider();
		using ServiceProvider second = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider inFirst = first.GetRequiredService<ITextExtractTemplateProvider>();
		ITextExtractTemplateProvider inSecond = second.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.True(HoldsNothing(inFirst));
		Assert.True(HoldsNothing(inSecond));
		Assert.NotSame(inFirst, inSecond);
	}

	/// <summary>The files of a template directory are read again by a container that is built after they were edited, which is how a host picks up changed files.</summary>
	[Fact]
	public void Find_AContainerBuiltAfterTheFilesWereEdited_SeesTheEditedCatalog()
	{
		// Arrange
		string path = WriteDirectory(FIRST_COMMAND);
		ServiceCollection services = DirectoryOnly(path);
		using ServiceProvider before = services.BuildServiceProvider();
		Assert.NotNull(before.GetRequiredService<ITextExtractTemplateProvider>().Find(LAB_PLATFORM, FIRST_COMMAND));

		// Act
		_ = WriteDirectory(SECOND_COMMAND);
		using ServiceProvider after = services.BuildServiceProvider();

		// Assert
		ITextExtractTemplateProvider rebuilt = after.GetRequiredService<ITextExtractTemplateProvider>();
		Assert.NotNull(rebuilt.Find(LAB_PLATFORM, SECOND_COMMAND));
		Assert.Null(rebuilt.Find(LAB_PLATFORM, FIRST_COMMAND));
		Assert.Null(before.GetRequiredService<ITextExtractTemplateProvider>().Find(LAB_PLATFORM, SECOND_COMMAND));
	}

	/// <summary>The default domain and a keyed domain of one container share the directory provider, so its cache exists once: files edited after the first lookup are not seen by either domain.</summary>
	[Fact]
	public void Find_TheDomainsOfOneContainer_ShareOneDirectoryProviderAndItsCache()
	{
		// Arrange
		string path = WriteDirectory(FIRST_COMMAND);
		ServiceCollection services = DirectoryOnly(path);
		_ = services.AddNetTiller(serviceKey: "lab").AddTemplateProvider(Identifying("mine", LAB_PLATFORM, "show three"));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.NotNull(provider.GetRequiredService<ITextExtractTemplateProvider>().Find(LAB_PLATFORM, FIRST_COMMAND));

		// Act
		_ = WriteDirectory(SECOND_COMMAND);

		// Assert
		ITextExtractTemplateProvider keyed = provider.GetRequiredKeyedService<ITextExtractTemplateProvider>("lab");
		Assert.IsType<CompositeTemplateProvider>(keyed);
		Assert.Null(keyed.Find(LAB_PLATFORM, SECOND_COMMAND));
		Assert.NotNull(keyed.Find(LAB_PLATFORM, FIRST_COMMAND));
		Assert.Null(provider.GetRequiredService<ITextExtractTemplateProvider>().Find(LAB_PLATFORM, SECOND_COMMAND));
	}
}
