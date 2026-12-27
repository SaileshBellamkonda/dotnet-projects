// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MongoDbAtlasLocal;

public sealed class MongoDbAtlasLocalBuilderTest
{
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xunit passes the builder of the theory data.")]
	[Theory]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[ClassData(typeof(MongoDbAtlasLocalBuilderConfigurations))]
	public void ThrowsArgumentExceptionWhenInitScriptIsInvalid(MongoDbAtlasLocalBuilder mongoDbAtlasLocalBuilder)
	{
		Assert.Throws<ArgumentException>(mongoDbAtlasLocalBuilder.Build);
	}

	[Theory]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[InlineData("", MongoDbAtlasLocalBuilder.DefaultPassword)]
	[InlineData(MongoDbAtlasLocalBuilder.DefaultUsername, "")]
	public void ThrowsArgumentExceptionWhenCredentialsAreIncomplete(string username, string password)
	{
		var mongoDbAtlasLocalBuilder = new MongoDbAtlasLocalBuilder(TestSession.GetImageFromDockerfile()).WithUsername(username).WithPassword(password);
		Assert.Throws<ArgumentException>(mongoDbAtlasLocalBuilder.Build);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "xunit creates it from the ClassData attribute.")]
	private sealed class MongoDbAtlasLocalBuilderConfigurations : TheoryData<MongoDbAtlasLocalBuilder>
	{
		public MongoDbAtlasLocalBuilderConfigurations()
		{
			var mongoDbAtlasLocalBuilder = new MongoDbAtlasLocalBuilder(TestSession.GetImageFromDockerfile());
			Add(mongoDbAtlasLocalBuilder.WithInitScript("01-movies.txt"));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent("01-movies.txt", string.Empty));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent("01-movies.JS", string.Empty));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent("scripts/01-movies.js", string.Empty));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent("scripts\\01-movies.js", string.Empty));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent(string.Empty, string.Empty));
			Add(mongoDbAtlasLocalBuilder.WithInitScriptContent("01-movies.js", null!));
		}
	}
}
