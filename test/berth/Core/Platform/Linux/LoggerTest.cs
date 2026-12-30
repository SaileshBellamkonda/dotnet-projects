// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name states what the type stands for in the tests.")]
public abstract class LoggerTest(FakeLogger fakeLogger) : IAsyncLifetime
{
	private readonly FakeLogger _fakeLogger = fakeLogger;

	public async ValueTask InitializeAsync() => await new ContainerBuilder(CommonImages.Alpine)
			.WithCommand(CommonCommands.SleepInfinity)
			.WithLogger(_fakeLogger)
			.Build()
			.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void LogContainerRuntimeInformationOnce(int _) => Assert.Contains("Connected to Docker", _fakeLogger.Collector.GetSnapshot()[0].Message, StringComparison.Ordinal);

	protected virtual ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

	[UsedImplicitly]
	public sealed class SingleInstanceTest : LoggerTest
	{
		public SingleInstanceTest()
			: base(new SingleInstance())
		{
		}
	}

	[UsedImplicitly]
	public sealed class SharedInstanceTest(LoggerTest.SharedInstance sharedInstance) : LoggerTest(sharedInstance), IClassFixture<SharedInstance>
	{
	}

	[UsedImplicitly]
	[Collection(nameof(SharedCollection))]
	public sealed class SharedCollectionTest1(LoggerTest.SharedInstance sharedInstance) : LoggerTest(sharedInstance)
	{
	}

	[UsedImplicitly]
	[Collection(nameof(SharedCollection))]
	public sealed class SharedCollectionTest2(LoggerTest.SharedInstance sharedInstance) : LoggerTest(sharedInstance)
	{
	}

	public sealed class SingleInstance : FakeLogger
	{
		// Ctor ITestOutputHelper
	}

	public sealed class SharedInstance : FakeLogger
	{
		// Ctor IMessageSink
	}

	[CollectionDefinition(nameof(SharedCollection))]
	public sealed class SharedCollection : ICollectionFixture<SharedInstance>
	{
		// Ctor IMessageSink
	}
}
