// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Builders;

public sealed class ComposeBuilderTest
{
	private static readonly string _composeFilePath = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"), "compose.yml");

	static ComposeBuilderTest()
	{
		_ = Directory.CreateDirectory(Path.GetDirectoryName(_composeFilePath)!);

		File.WriteAllText(_composeFilePath, $"""
			services:
				web:
					image: "{CommonImages.Nginx.FullName}"
			""".Replace("\t", "  ", StringComparison.Ordinal));
	}

	[Fact]
	public void BuildsWhenComposeFilesInDifferentDirectoriesShareTheirName()
	{
		// Given
		// The Docker Compose files keep the path they have on the test host,
		// which allows Docker Compose files to share their name.
		string composeFilePath = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"), Path.GetFileName(_composeFilePath));

		_ = Directory.CreateDirectory(Path.GetDirectoryName(composeFilePath)!);
		File.Copy(_composeFilePath, composeFilePath);

		// When
		Exception? exception = Record.Exception(() => new ComposeBuilder().WithComposeFile(_composeFilePath, composeFilePath).Build());

		// Then
		Assert.Null(exception);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenComposeFileIsNotSet()
	{
		// Given
		var composeBuilder = new ComposeBuilder();

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

		// Then
		Assert.StartsWith("At least one Docker Compose file must be set.", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsFileNotFoundExceptionWhenComposeFileDoesNotExist() => Assert.Throws<FileNotFoundException>(() => new ComposeBuilder().WithComposeFile(Path.Combine(TestSession.TempDirectoryPath, "not-found.yml")).Build());

	[Fact]
	public void AppendsRandomSuffixToProjectNamePrefix()
	{
		// Given
		const string projectNamePrefix = "unit-test";

		// When
		ComposeContainer composeContainer = new ComposeBuilder().WithComposeFile(_composeFilePath).WithProjectNamePrefix(projectNamePrefix).Build();

		// Then
		Assert.StartsWith(projectNamePrefix + "-", composeContainer.ProjectName, StringComparison.Ordinal);
		Assert.NotEqual(projectNamePrefix, composeContainer.ProjectName);
	}

	[Theory]
	[InlineData("-invalid")]
	[InlineData("_invalid")]
	[InlineData("Invalid")]
	[InlineData("invalid name")]
	public void ThrowsArgumentExceptionWhenProjectNamePrefixIsInvalid(string projectNamePrefix)
	{
		// Given
		ComposeBuilder composeBuilder = new ComposeBuilder().WithComposeFile(_composeFilePath).WithProjectNamePrefix(projectNamePrefix);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

		// Then
		Assert.StartsWith("The Docker Compose project name prefix must start with", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenProjectNamePrefixIsTooLong()
	{
		// Given
		string projectNamePrefix = new string('a', 55);
		ComposeBuilder composeBuilder = new ComposeBuilder().WithComposeFile(_composeFilePath).WithProjectNamePrefix(projectNamePrefix);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

		// Then
		Assert.StartsWith("The Docker Compose project name prefix must not exceed", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsArgumentExceptionWhenReuseIsEnabled()
	{
		// Given
		ComposeBuilder composeBuilder = new ComposeBuilder().WithComposeFile(_composeFilePath).WithReuse(true);

		// When
		ArgumentException exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

		// Then
		Assert.StartsWith("Reuse cannot be used", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ThrowsComposeServiceNotExposedExceptionWhenServiceIsNotExposed()
	{
		// Given
		ComposeContainer composeContainer = new ComposeBuilder().WithComposeFile(_composeFilePath).Build();

		// When
		ComposeServiceNotExposedException exception = Assert.Throws<ComposeServiceNotExposedException>(() => composeContainer.GetServicePort("web", 80));

		// Then
		Assert.Contains("'web-1'", exception.Message, StringComparison.Ordinal);
	}
}
