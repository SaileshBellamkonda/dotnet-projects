// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Grafana;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class GrafanaContainerTest : IAsyncLifetime
{
	private readonly GrafanaContainer _grafanaContainer;

	private readonly string _username;

	private readonly string _password;

	private GrafanaContainerTest(GrafanaContainer grafanaContainer, string username, string password)
	{
		_grafanaContainer = grafanaContainer;
		_username = username;
		_password = password;
	}

	// # --8<-- [start:UseGrafanaContainer]
	public async ValueTask InitializeAsync() => await _grafanaContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetCurrentOrganizationReturnsHttpStatusCodeOk()
	{
		// Given
		string authToken = Convert.ToBase64String(Encoding.Default.GetBytes(string.Join(":", _username, _password)));

		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_grafanaContainer.GetBaseAddress());
		httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authToken);

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("api/org", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		Assert.Equal(_grafanaContainer.GetBaseAddress(), _grafanaContainer.GetConnectionString());
	}
	// # --8<-- [end:UseGrafanaContainer]

	protected virtual async ValueTask DisposeAsyncCore() => await _grafanaContainer.DisposeAsync()
			.ConfigureAwait(false);

	// # --8<-- [start:CreateGrafanaContainer]
	[UsedImplicitly]
	public sealed class GrafanaDefaultConfiguration : GrafanaContainerTest
	{
		public GrafanaDefaultConfiguration()
			: base(new GrafanaBuilder(TestSession.GetImageFromDockerfile()).Build(), GrafanaBuilder.DEFAULT_USERNAME, GrafanaBuilder.DEFAULT_PASSWORD)
		{
		}
	}

	[UsedImplicitly]
	public sealed class CustomCredentialsConfiguration : GrafanaContainerTest
	{
		private static readonly string _customUsername = Guid.NewGuid().ToString("D");

		private static readonly string _customPassword = Guid.NewGuid().ToString("D");

		public CustomCredentialsConfiguration()
			: base(new GrafanaBuilder(TestSession.GetImageFromDockerfile()).WithUsername(_customUsername).WithPassword(_customPassword).Build(), _customUsername, _customPassword)
		{
		}
	}

	[UsedImplicitly]
	public sealed class NoAuthCredentialsConfiguration : GrafanaContainerTest
	{
		public NoAuthCredentialsConfiguration()
			: base(new GrafanaBuilder(TestSession.GetImageFromDockerfile()).WithAnonymousAccessEnabled().Build(), string.Empty, string.Empty)
		{
		}
	}
	// # --8<-- [end:CreateGrafanaContainer]
}
