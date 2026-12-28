// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.IO;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using Xunit;

	public sealed class ComposeBuilderTest
	{
		private static readonly string ComposeFilePath = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"), "compose.yml");

		static ComposeBuilderTest()
		{
			_ = Directory.CreateDirectory(Path.GetDirectoryName(ComposeFilePath)!);

			File.WriteAllText(ComposeFilePath, $"""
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
			var composeFilePath = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"), Path.GetFileName(ComposeFilePath));

			_ = Directory.CreateDirectory(Path.GetDirectoryName(composeFilePath)!);
			File.Copy(ComposeFilePath, composeFilePath);

			// When
			var exception = Record.Exception(() => new ComposeBuilder().WithComposeFile(ComposeFilePath, composeFilePath).Build());

			// Then
			Assert.Null(exception);
		}

		[Fact]
		public void ThrowsArgumentExceptionWhenComposeFileIsNotSet()
		{
			// Given
			var composeBuilder = new ComposeBuilder();

			// When
			var exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

			// Then
			Assert.StartsWith("At least one Docker Compose file must be set.", exception.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void ThrowsFileNotFoundExceptionWhenComposeFileDoesNotExist()
		{
			Assert.Throws<FileNotFoundException>(() => new ComposeBuilder().WithComposeFile(Path.Combine(TestSession.TempDirectoryPath, "not-found.yml")).Build());
		}

		[Fact]
		public void AppendsRandomSuffixToProjectNamePrefix()
		{
			// Given
			const string projectNamePrefix = "unit-test";

			// When
			var composeContainer = new ComposeBuilder().WithComposeFile(ComposeFilePath).WithProjectNamePrefix(projectNamePrefix).Build();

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
			var composeBuilder = new ComposeBuilder().WithComposeFile(ComposeFilePath).WithProjectNamePrefix(projectNamePrefix);

			// When
			var exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

			// Then
			Assert.StartsWith("The Docker Compose project name prefix must start with", exception.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void ThrowsArgumentExceptionWhenProjectNamePrefixIsTooLong()
		{
			// Given
			var projectNamePrefix = new string('a', 55);
			var composeBuilder = new ComposeBuilder().WithComposeFile(ComposeFilePath).WithProjectNamePrefix(projectNamePrefix);

			// When
			var exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

			// Then
			Assert.StartsWith("The Docker Compose project name prefix must not exceed", exception.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void ThrowsArgumentExceptionWhenReuseIsEnabled()
		{
			// Given
			var composeBuilder = new ComposeBuilder().WithComposeFile(ComposeFilePath).WithReuse(true);

			// When
			var exception = Assert.Throws<ArgumentException>(composeBuilder.Build);

			// Then
			Assert.StartsWith("Reuse cannot be used", exception.Message, StringComparison.Ordinal);
		}

		[Fact]
		public void ThrowsComposeServiceNotExposedExceptionWhenServiceIsNotExposed()
		{
			// Given
			var composeContainer = new ComposeBuilder().WithComposeFile(ComposeFilePath).Build();

			// When
			var exception = Assert.Throws<ComposeServiceNotExposedException>(() => composeContainer.GetServicePort("web", 80));

			// Then
			Assert.Contains("'web-1'", exception.Message, StringComparison.Ordinal);
		}
	}
}
