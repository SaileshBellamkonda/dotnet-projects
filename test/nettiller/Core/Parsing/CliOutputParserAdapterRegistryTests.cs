// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the driver registry of the adapter that presents an <see cref="ICliOutputParser"/> to the structured chain: the adapter has no registry of its own to fall back to, so it is refused without one, and it asks the registry it was given and no other.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliOutputParserAdapterRegistryTests
{
	private const string NO_REGISTRY = "The output parser adapter names the fallback platforms of a platform from a driver registry, and none was given. Pass the driver registry that the driver configuration of the host builds.";

	private static PlatformDescriptor StubDescriptor() => new() { Name = "stub_os", TemplatePlatform = "stub_os", TemplateFallbackPlatforms = ["stub_fallback"] };

	/// <summary>
	/// Verifies that an adapter built without a registry is refused with the fixed text, and that no registry of built-in drivers takes its place.
	/// </summary>
	[Fact]
	public void Constructor_WithoutARegistry_IsRefusedWithTheFixedText()
	{
		// Arrange & Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => new CliOutputParserAdapter(new RecordingParser([]), registry: null));

		// Assert
		Assert.Equal(NO_REGISTRY, failure.Message);
	}

	/// <summary>
	/// Verifies that the adapter asks the fallbacks of the driver in the registry it was given, a registry that holds one stub driver and no built-in one: the stub platform gets the fallback its driver lists, and a name of a built-in driver that the registry does not
	/// hold is asked alone.
	/// </summary>
	[Fact]
	public void TryParse_WithARegistryOfOnlyAStubDriver_AsksTheFallbacksOfTheStubAndNoBuiltInOnes()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("stub_os", static () => new DescriptorDriver(StubDescriptor())).Build();
		List<string> platforms = [];
		CliOutputParserAdapter adapter = new(new RecordingParser(platforms), registry);

		// Act
		_ = adapter.TryParse("stub_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);
		_ = adapter.TryParse("cisco_xe", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["stub_os", "stub_fallback", "cisco_xe"], platforms);
	}

	/// <summary>
	/// Verifies that the parser chain of a container asks the fallbacks of a platform from the driver registry that the container holds, here a registry that the application registered with a stub driver that no
	/// built-in driver serves: the chain's adapter was given that registry, so the stub platform gets the fallback its driver lists, and a chain that was given any other registry asks the platform alone.
	/// </summary>
	[Fact]
	public void ParserChain_OfAContainerWithARegistryOfTheApplication_AsksTheFallbacksFromThatRegistry()
	{
		// Arrange
		DeviceDriverRegistry own = DeviceDriverRegistry.CreateEmptyBuilder().Add("stub_os", static () => new DescriptorDriver(StubDescriptor())).Build();
		List<string> platforms = [];
		ServiceCollection services = [];
		_ = services.AddSingleton(own);
		_ = services.AddSingleton<ICliOutputParser>(new RecordingParser(platforms));
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		_ = chain.TryParse("stub_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(own, provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.Equal(["stub_os", "stub_fallback"], platforms);
	}

	private sealed class RecordingParser(List<string> platforms) : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			platforms.Add(platform);
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}
	}
}
