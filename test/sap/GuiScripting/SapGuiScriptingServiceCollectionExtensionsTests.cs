// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Tests of <see cref="SapGuiScriptingServiceCollectionExtensions.AddSapGuiScripting"/>: resolution, <c>TryAdd</c> semantics, and validation at startup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiScriptingServiceCollectionExtensionsTests
{
	private static int Count<TService>(ServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(TService));

	/// <summary>
	/// Verifies the argument check.
	/// </summary>
	[Fact]
	public void AddSapGuiScripting_NullServices_Throws() => Assert.Throws<ArgumentNullException>(static () => SapGuiScriptingServiceCollectionExtensions.AddSapGuiScripting(null!));

	/// <summary>
	/// Verifies that the connector resolves with the validated range, without a <see cref="TimeProvider"/> or a logger factory being registered.
	/// </summary>
	[Fact]
	public async Task AddSapGuiScripting_ConnectorResolvesWithTheValidatedRange()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISapGuiConnector connector = provider.GetRequiredService<ISapGuiConnector>();

		// Assert
		Assert.IsType<SapGuiScriptingConnector>(connector);
		Assert.Equal(new SapGuiVersionRange(new SapGuiVersion(7, 40), new SapGuiVersion(8, 10)), connector.SupportedVersions);
		Assert.Same(connector, provider.GetRequiredService<ISapGuiConnector>());
	}

	/// <summary>
	/// Verifies that the configure callback reaches the connector.
	/// </summary>
	[Fact]
	public async Task AddSapGuiScripting_ConfigureCallback_NarrowsTheSupportedRange()
	{
		// Arrange
		SapGuiVersionRange narrowed = new(new SapGuiVersion(8, 10), new SapGuiVersion(8, 10));
		ServiceCollection services = new();
		services.AddSapGuiScripting(options => options.SupportedVersions = narrowed);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISapGuiConnector connector = provider.GetRequiredService<ISapGuiConnector>();

		// Assert
		Assert.Equal(narrowed, connector.SupportedVersions);
	}

	/// <summary>
	/// Verifies that the STA dispatcher resolves as a singleton and is disposed with the provider.
	/// </summary>
	[Fact]
	public async Task AddSapGuiScripting_StaDispatcher_IsASingletonDisposedWithTheProvider()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting();
		ServiceProvider provider = services.BuildServiceProvider();
		ISapGuiStaDispatcher dispatcher = provider.GetRequiredService<ISapGuiStaDispatcher>();

		// Act
		await provider.DisposeAsync();

		// Assert
		Assert.IsType<SapGuiStaDispatcher>(dispatcher);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => dispatcher.InvokeAsync(static () => 1, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that a connector that the host registered first is kept.
	/// </summary>
	[Fact]
	public async Task AddSapGuiScripting_PreRegisteredConnector_IsKept()
	{
		// Arrange
		StubConnector own = new();
		ServiceCollection services = new();
		services.AddSingleton<ISapGuiConnector>(own);
		services.AddSapGuiScripting();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISapGuiConnector resolved = provider.GetRequiredService<ISapGuiConnector>();

		// Assert
		Assert.Same(own, resolved);
		Assert.Equal(1, Count<ISapGuiConnector>(services));
	}

	/// <summary>
	/// Verifies that a dispatcher and a ROT accessor that the host registered first are the ones that the library connector uses.
	/// </summary>
	[Fact]
	public async Task AddSapGuiScripting_PreRegisteredCollaborators_AreUsedByTheConnector()
	{
		// Arrange
		FakeComNode engine = new FakeComNode("engine").WithValue("MajorVersion", 8100);
		FakeComNode root = new FakeComNode("rot").WithMethod("GetScriptingEngine", _ => engine);
		FakeRotAccessor rot = new(root);
		ServiceCollection services = new();
		services.AddSingleton<IComDispatcher>(new FakeComDispatcher());
		services.AddSingleton<ISapGuiRotAccessor>(rot);
		services.AddSapGuiScripting();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		using ISapGuiApplication application = provider.GetRequiredService<ISapGuiConnector>().Connect();

		// Assert
		Assert.Equal(["SAPGUI"], rot.Requests);
		Assert.Equal(new SapGuiVersion(8, 10), application.Version);
	}

	/// <summary>
	/// Verifies that calling the registration again adds no descriptor, so a library that registers it is safe to combine with the host.
	/// </summary>
	[Fact]
	public void AddSapGuiScripting_CalledTwice_AddsNoDuplicateDescriptors()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting();
		int afterFirst = services.Count;

		// Act
		services.AddSapGuiScripting();

		// Assert
		Assert.Equal(afterFirst, services.Count);
		Assert.Equal(1, Count<ISapGuiConnector>(services));
		Assert.Equal(1, Count<IComDispatcher>(services));
		Assert.Equal(1, Count<ISapGuiRotAccessor>(services));
		Assert.Equal(1, Count<ISapGuiStaDispatcher>(services));
		Assert.Equal(1, Count<IValidateOptions<SapGuiScriptingOptions>>(services));
	}

	/// <summary>
	/// Verifies that the default options pass the startup validation.
	/// </summary>
	[Fact]
	public async Task StartupValidation_DefaultOptions_Passes()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? failure = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a supported range that is wider than the validated releases fails the startup validation, but not the registration.
	/// </summary>
	[Fact]
	public async Task StartupValidation_WidenedSupportedVersions_Fails()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting(options => options.SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 0), new SapGuiVersion(8, 20)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		// Assert
		Assert.Contains("SupportedVersions", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that invalid timing values fail the startup validation.
	/// </summary>
	[Fact]
	public async Task StartupValidation_InvalidTiming_Fails()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting(options => options.DefaultTimeout = TimeSpan.Zero);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		// Assert
		Assert.Contains("DefaultTimeout", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A connector that stands in for one the host registered.</summary>
	private sealed class StubConnector : ISapGuiConnector
	{
		public SapGuiVersionRange SupportedVersions => default;

		public ISapGuiApplication Connect() => throw new NotSupportedException();
	}
}
