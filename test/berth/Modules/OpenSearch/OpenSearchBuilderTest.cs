// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.OpenSearch;

public sealed class OpenSearchBuilderTest
{
	[Theory]
	[InlineData("opensearchproject/opensearch:1.0.0")]
	[InlineData("opensearchproject/opensearch:1.1.0")]
	[InlineData("opensearchproject/opensearch:2.11.0")]
	[InlineData("opensearchproject/opensearch:2.11.1")]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ShouldUseHardcodedDefaultPassword(string image)
	{
		// Given
		OpenSearchContainer opensearchContainer = new OpenSearchBuilder(image).Build();

		// When
		NetworkCredential credentials = opensearchContainer.GetCredentials();

		// Then
		Assert.Equal("admin", credentials.Password);
	}
}
