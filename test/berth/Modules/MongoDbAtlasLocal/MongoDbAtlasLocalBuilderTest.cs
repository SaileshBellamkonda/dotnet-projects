// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MongoDbAtlasLocal;

public sealed class MongoDbAtlasLocalBuilderTest
{
	[Theory]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[InlineData(true, "01-movies.txt", null)]
	[InlineData(false, "01-movies.txt", "")]
	[InlineData(false, "01-movies.JS", "")]
	[InlineData(false, "scripts/01-movies.js", "")]
	[InlineData(false, "scripts\\01-movies.js", "")]
	[InlineData(false, "", "")]
	[InlineData(false, "01-movies.js", null)]
	public void ThrowsArgumentExceptionWhenInitScriptIsInvalid(bool fromFile, string script, string? content)
	{
		MongoDbAtlasLocalBuilder builder = new(TestSession.GetImageFromDockerfile());
		MongoDbAtlasLocalBuilder mongoDbAtlasLocalBuilder = fromFile ? builder.WithInitScript(script) : builder.WithInitScriptContent(script, content!);

		Assert.Throws<ArgumentException>(mongoDbAtlasLocalBuilder.Build);
	}

	[Theory]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[InlineData("", MongoDbAtlasLocalBuilder.DEFAULT_PASSWORD)]
	[InlineData(MongoDbAtlasLocalBuilder.DEFAULT_USERNAME, "")]
	public void ThrowsArgumentExceptionWhenCredentialsAreIncomplete(string username, string password)
	{
		MongoDbAtlasLocalBuilder mongoDbAtlasLocalBuilder = new MongoDbAtlasLocalBuilder(TestSession.GetImageFromDockerfile()).WithUsername(username).WithPassword(password);
		Assert.Throws<ArgumentException>(mongoDbAtlasLocalBuilder.Build);
	}
}
