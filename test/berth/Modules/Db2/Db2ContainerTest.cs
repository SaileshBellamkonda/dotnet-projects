// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// Explicit, so that nothing starts the image unasked: downloading or using it accepts IBM's license agreement. The build
// does not copy IBM's native client: to run a test on Linux, put clidriver/lib of the package on LD_LIBRARY_PATH.
// The container belongs to the test, not to a class fixture, so that nothing starts it while the tests are not run.
namespace GoldBull.Berth.Modules.Db2;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public abstract class Db2ContainerTest : IAsyncLifetime
{
	private readonly Db2Container _db2Container;

	private Db2ContainerTest(Db2Builder db2Builder)
	{
		_db2Container = db2Builder.Build();
	}

	public async ValueTask InitializeAsync()
	{
		await _db2Container.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ConnectionStateReturnsOpen()
	{
		// Given
		using DB2Connection connection = new(_db2Container.GetConnectionString());

		// When
		connection.Open();

		// Then
		Assert.Equal(ConnectionState.Open, connection.State);
		Assert.Equal(_db2Container.GetConnectionString(), _db2Container.GetConnectionString(ConnectionMode.Host));
	}

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecScriptReturnsSuccessful()
	{
		// Given
		const string scriptContent = "SELECT 1 FROM SYSIBM.SYSDUMMY1;";

		// When
		var execResult = await _db2Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _db2Container.DisposeAsync();
	}

	private static Db2Builder Configure()
	{
		return new Db2Builder(TestSession.GetImageFromDockerfile()).WithAcceptLicenseAgreement(true);
	}

	[UsedImplicitly]
	public sealed class Db2DefaultConfiguration : Db2ContainerTest
	{
		public Db2DefaultConfiguration()
			: base(Configure())
		{
		}
	}

	[UsedImplicitly]
	public sealed class Db2WaitForDatabaseConfiguration : Db2ContainerTest
	{
		public Db2WaitForDatabaseConfiguration()
			: base(Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DB2Factory.Instance)))
		{
		}
	}
}
