// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Builders;

public sealed class BuildKitImageFromDockerfileBuilderTest
{
	[Fact]
	public void BuildsWithDefaultConfiguration()
	{
		// Given
		var buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli);

		// When
		Exception? exception = Record.Exception(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.Null(exception);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenReuseIsEnabled()
	{
		// Given
		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithReuse(true);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith("Building an image does not support the reuse feature.", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("-invalid")]
	[InlineData("invalid id")]
	[InlineData("../invalid")]
	[InlineData("invalid/id")]
	public void ThrowsArgumentExceptionWhenSecretIdIsInvalid(string secretId)
	{
		// Given
		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSecret(secretId, "value");

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith($"The build secret id '{secretId}' must start with", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsFileNotFoundExceptionWhenSecretFileDoesNotExist()
	{
		// Given
		string secretFilePath = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"));

		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSecret("mysecret", FilePath.Of(secretFilePath));

		// When
		FileNotFoundException exception = Assert.Throws<FileNotFoundException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.Equal($"The build secret file '{secretFilePath}' does not exist.", exception.Message);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenSshIdIsInvalid()
	{
		// Given
		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSsh("invalid id");

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith("The SSH id 'invalid id' must start with", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenSshPathIsMissing()
	{
		// Given
		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSsh("default");

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith("The SSH id 'default' does not set a path.", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void ThrowsArgumentExceptionWhenSshPathIsEmpty(string? sshPath)
	{
		// Given
		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSsh("default", sshPath!);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith("The SSH id 'default' does not set a path.", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenSshPathContainsComma()
	{
		// Given
		string sshPath = Path.Combine(TestSession.TempDirectoryPath, "ssh,agent.sock");

		BuildKitImageFromDockerfileBuilder buildKitImageFromDockerfileBuilder = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli).WithSsh("default", sshPath);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(buildKitImageFromDockerfileBuilder.Build);

		// Then
		Assert.StartsWith($"The SSH path '{sshPath}' cannot contain a comma", exception.Message, StringComparison.Ordinal);
	}
}
