// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Firestore;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public sealed class FirestoreContainerTest : IAsyncLifetime
{
	private readonly FirestoreContainer _firestoreContainer = new FirestoreBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _firestoreContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _firestoreContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetSnapshotReturnsSetDocument()
	{
		// Given
		const string collection = "db";

		string projectId = Guid.NewGuid().ToString("D");

		string documentId = Guid.NewGuid().ToString("D");

		Dictionary<string, string> documentData = new Dictionary<string, string>();
		documentData.Add("id", documentId);

		FirestoreDbBuilder firestoreDbBuilder = new FirestoreDbBuilder();
		firestoreDbBuilder.ProjectId = projectId;
		firestoreDbBuilder.Endpoint = _firestoreContainer.GetEmulatorEndpoint();
		firestoreDbBuilder.ChannelCredentials = ChannelCredentials.Insecure;

		FirestoreDb firestoreDb = await firestoreDbBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		_ = await firestoreDb.Collection(collection).Document().SetAsync(documentData, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		QuerySnapshot querySnapshot = await firestoreDb.Collection(collection).GetSnapshotAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(documentData, querySnapshot.Documents.Select(document => document.ConvertTo<Dictionary<string, string>>()).Single());
		Assert.Equal(_firestoreContainer.GetEmulatorEndpoint(), _firestoreContainer.GetConnectionString());
	}
}
