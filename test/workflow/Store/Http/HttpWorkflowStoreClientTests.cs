// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves how <see cref="WorkflowStoreHttpServiceCollectionExtensions"/> builds the store's <see cref="HttpClient"/>: its
/// connections are recycled so a long-lived worker follows DNS changes of the remote API, and an unusable
/// <see cref="HttpWorkflowStoreOptions.ApiKey"/> or <see cref="HttpWorkflowStoreOptions.BaseAddress"/> is refused with a message naming it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpWorkflowStoreClientTests
{
	private const string SERVICE_KEY = "tenant-a";

	/// <summary>Verifies that the handler recycles pooled connections after the documented lifetime.</summary>
	[Fact]
	public void CreateHandler_RecyclesPooledConnections()
	{
		// Act
		using HttpMessageHandler handler = WorkflowStoreHttpServiceCollectionExtensions.CreateHandler();

		// Assert
		SocketsHttpHandler sockets = Assert.IsType<SocketsHttpHandler>(handler);
		Assert.Equal(WorkflowStoreHttpServiceCollectionExtensions.HandlerPooledConnectionLifetime, sockets.PooledConnectionLifetime);
		Assert.True(sockets.PooledConnectionLifetime > TimeSpan.Zero);
	}

	/// <summary>Verifies that a blank API key is refused when the store is resolved, naming the option.</summary>
	/// <param name="apiKey">The API key to configure.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData("", null)]
	[InlineData("  ", null)]
	[InlineData("", SERVICE_KEY)]
	public void ABlankApiKey_ThrowsAtResolutionNamingTheOption(string apiKey, string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, options => options.ApiKey = apiKey);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Resolve(provider, serviceKey));

		// Assert
		Assert.Contains(nameof(HttpWorkflowStoreOptions.ApiKey), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a missing or relative base address is refused when the store is resolved, naming the option.</summary>
	/// <param name="baseAddress">The base address to configure, or <see langword="null"/> for none.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("/relative", null)]
	[InlineData("/relative", SERVICE_KEY)]
	public void AMissingOrRelativeBaseAddress_ThrowsAtResolutionNamingTheOption(string? baseAddress, string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, options => options.BaseAddress = baseAddress is null ? null! : new Uri(baseAddress, UriKind.Relative));

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Resolve(provider, serviceKey));

		// Assert
		Assert.Contains(nameof(HttpWorkflowStoreOptions.BaseAddress), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that valid options resolve a store.</summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void ValidOptions_ResolveAStore(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, static _ => { });

		// Act
		IWorkflowStore store = Resolve(provider, serviceKey);

		// Assert
		Assert.IsType<HttpWorkflowStore>(store);
	}

	private static IWorkflowStore Resolve(ServiceProvider provider, string? serviceKey)
		=> serviceKey is null ? provider.GetRequiredService<IWorkflowStore>() : provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey);

	private static ServiceProvider Register(string? serviceKey, Action<HttpWorkflowStoreOptions> mutate)
	{
		ServiceCollection services = new();
		services.AddHttpWorkflowStore(
			options =>
			{
				options.BaseAddress = new Uri("https://workflow-api.internal");
				options.HubName = "default";
				options.ApiKey = "key";
				mutate(options);
			},
			serviceKey);
		return services.BuildServiceProvider();
	}
}
