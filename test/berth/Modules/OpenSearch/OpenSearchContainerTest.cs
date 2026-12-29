// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// <!-- -8<- [start:BaseClass] -->
namespace GoldBull.Berth.Modules.OpenSearch;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class OpenSearchContainerTest : IAsyncLifetime
{
	private const string INDEX_NAME = "gb-berth";

	private readonly OpenSearchContainer _openSearchContainer;

	private OpenSearchContainerTest(OpenSearchContainer openSearchContainer)
	{
		_openSearchContainer = openSearchContainer;
	}

	public async ValueTask InitializeAsync() => await _openSearchContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}
	// <!-- -8<- [end:BaseClass] -->

	// <!-- -8<- [start:PingExample] -->
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PingReturnsValidResponse()
	{
		// Given
		OpenSearchClient client = CreateClient();

		// When
		PingResponse response = await client.PingAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(response.IsValid);
		Assert.Equal(_openSearchContainer.GetConnectionString(), _openSearchContainer.GetConnectionString(ConnectionMode.Host));
	}
	// <!-- -8<- [end:PingExample] -->

	// <!-- -8<- [start:CreateIndexAndAlias] -->
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ShouldCreateIndexAndAlias()
	{
		// Given
		OpenSearchClient client = CreateClient();

		IndexName index = Indices.Index(INDEX_NAME);

		var alias = new Name(INDEX_NAME + "-alias");

		// When
		CreateIndexResponse createIndexResponse = await CreateIndexAsync(client)
			.ConfigureAwait(true);

		PutAliasResponse createAliasResponse = await client.Indices.PutAliasAsync(index, alias, ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(createIndexResponse.IsValid);
		Assert.True(createAliasResponse.IsValid);
	}
	// <!-- -8<- [end:CreateIndexAndAlias] -->

	// <!-- -8<- [start:IndexingDocument] -->
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ShouldIndexAndSearchForDocument()
	{
		// Given
		OpenSearchClient client = CreateClient();

		var document = new Document(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"));

		// When
		IIndexRequest<Document> indexRequest(IndexDescriptor<Document> i) =>
			i.Index(INDEX_NAME).Id(document.Id).Refresh(Refresh.True);

		ISearchRequest searchRequest(SearchDescriptor<Document> s) =>
			s.Index(INDEX_NAME).Query(q => q.Match(m => m.Field("title").Query(document.Title)));

		CreateIndexResponse createIndexResponse = await CreateIndexAsync(client)
			.ConfigureAwait(true);

		IndexResponse indexResponse = await client.IndexAsync(document, indexRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ISearchResponse<Document> searchResponse = await client.SearchAsync((Func<SearchDescriptor<Document>, ISearchRequest>)searchRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(createIndexResponse.IsValid);

		Assert.True(indexResponse.IsValid);
		Assert.Equal(document.Id, indexResponse.Id);

		Assert.True(searchResponse.IsValid);
		Assert.Single(searchResponse.Documents, item => document.Id.Equals(item.Id, StringComparison.Ordinal));
	}
	// <!-- -8<- [end:IndexingDocument] -->

	// <!-- -8<- [start:CreateIndexImplementation] -->
	private static Task<CreateIndexResponse> CreateIndexAsync(OpenSearchClient client)
	{
		static ICreateIndexRequest createIndexRequest(CreateIndexDescriptor c) =>
			c.Settings(s => s.NumberOfReplicas(0).NumberOfShards(1)).Map<Document>(m => m.AutoMap());

		return client.Indices.CreateAsync(Indices.Index(INDEX_NAME), createIndexRequest, TestContext.Current.CancellationToken);
	}
	// <!-- -8<- [end:CreateIndexImplementation] -->

	protected virtual ValueTask DisposeAsyncCore() => _openSearchContainer.DisposeAsync();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned client uses the settings for as long as the test runs.")]
	protected virtual OpenSearchClient CreateClient()
	{
		NetworkCredential credentials = _openSearchContainer.GetCredentials();

		var connectionString = new Uri(_openSearchContainer.GetConnectionString());
		Assert.Equal(Uri.UriSchemeHttps, connectionString.Scheme);

		ConnectionSettings connectionSettings = new ConnectionSettings(connectionString)
			.BasicAuthentication(credentials.UserName, credentials.Password)
			.ServerCertificateValidationCallback((_, _, _, _) => true);

		return new OpenSearchClient(connectionSettings);
	}

	// <!-- -8<- [start:InsecureNoAuth] -->
	[UsedImplicitly]
	public sealed class InsecureNoAuthConfiguration : OpenSearchContainerTest
	{
		public InsecureNoAuthConfiguration()
			: base(new OpenSearchBuilder(TestSession.GetImageFromDockerfile())
				.WithSecurityEnabled(false)
				.Build())
		{
		}

		protected override OpenSearchClient CreateClient()
		{
			var connectionString = new Uri(_openSearchContainer.GetConnectionString());
			Assert.Equal(Uri.UriSchemeHttp, connectionString.Scheme);

			return new OpenSearchClient(connectionString);
		}
	}
	// <!-- -8<- [end:InsecureNoAuth] -->

	// <!-- -8<- [start:SslBasicAuthDefaultCredentials] -->
	[UsedImplicitly]
	public sealed class SslBasicAuthDefaultCredentialsConfiguration : OpenSearchContainerTest
	{
		public SslBasicAuthDefaultCredentialsConfiguration()
			: base(new OpenSearchBuilder(TestSession.GetImageFromDockerfile())
				.Build())
		{
		}
	}
	// <!-- -8<- [end:SslBasicAuthDefaultCredentials] -->

	// <!-- -8<- [start:SslBasicAuthCustomCredentials] -->
	[UsedImplicitly]
	public sealed class SslBasicAuthCustomCredentialsConfiguration : OpenSearchContainerTest
	{
		public SslBasicAuthCustomCredentialsConfiguration()
			: base(new OpenSearchBuilder(TestSession.GetImageFromDockerfile())
				.WithPassword(new string([.. OpenSearchBuilder.DEFAULT_PASSWORD.Reverse()]))
				.Build())
		{
		}
	}
	// <!-- -8<- [end:SslBasicAuthCustomCredentials] -->

	[UsedImplicitly]
	private sealed record Document(string Id, string Title);
}
