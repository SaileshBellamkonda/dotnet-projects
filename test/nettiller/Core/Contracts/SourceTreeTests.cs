// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the helpers of the source scans: <see cref="CodeText"/> and <see cref="SourceTree"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SourceTreeTests
{
	/// <summary>
	/// Verifies that code after a literal that holds a comment mark stays in the text, so a scan sees a forbidden API there: a URL or a comment opener inside a string, verbatim, interpolated, raw or character literal is not a comment.
	/// </summary>
	/// <param name="line">A line of code with a literal that holds a comment mark, followed by a call that the determinism gates forbid.</param>
	[Theory]
	[InlineData("""Open("http://device"); Guid.NewGuid();""")]
	[InlineData("""Open("/*"); Guid.NewGuid(); Close("*/");""")]
	[InlineData("""Open("a \" // b"); Guid.NewGuid();""")]
	[InlineData("""Open(@"c:\"" // d\"); Guid.NewGuid();""")]
	[InlineData("""Open($"http://{host}/{{//}}"); Guid.NewGuid();""")]
	[InlineData("""Open($"{Url("http://x")}/y"); Guid.NewGuid();""")]
	[InlineData("""Open($"{started:HH//mm}"); Guid.NewGuid();""")]
	[InlineData("""Open($@"{name}\//"); Guid.NewGuid();""")]
	[InlineData(""""Open("""a " // b"""); Guid.NewGuid();"""")]
	[InlineData(""""Open($$"""{ // } {{Url("//")}}"""); Guid.NewGuid();"""")]
	[InlineData("""Open('"', '\'', "//"); Guid.NewGuid();""")]
	public void StripComments_WithACommentMarkInALiteral_KeepsTheCodeThatFollows(string line)
	{
		// Act
		string code = CodeText.StripComments(line);

		// Assert
		Assert.Equal(line, code);
	}

	/// <summary>
	/// Verifies that line comments and block comments are removed, in a hole of an interpolated string as well, and that an apostrophe in a directive does not hide the comments that follow.
	/// </summary>
	/// <param name="source">Source with comments.</param>
	/// <param name="expected">The source without them.</param>
	[Theory]
	[InlineData("a(); // Guid.NewGuid\r\nb();", "a(); \r\nb();")]
	[InlineData("a(/* Guid.NewGuid\nstill */1);", "a( 1);")]
	[InlineData("/// <summary>\"quoted\"</summary>\nb();", "\nb();")]
	[InlineData("x = $\"{1 /* c */}\";", "x = $\"{1  }\";")]
	[InlineData("#region it's here\nb(); // c", "#region it's here\nb(); ")]
	[InlineData(""""Open(@"""execution"" // id"); Guid.NewGuid(); // c"""", """"Open(@"""execution"" // id"); Guid.NewGuid(); """")]
	public void StripComments_WithComments_RemovesThem(string source, string expected)
	{
		// Act
		string code = CodeText.StripComments(source);

		// Assert
		Assert.Equal(expected, code);
	}

	/// <summary>
	/// Verifies that a missing solution file, a missing metadata key, a baked directory that does not exist and a missing source folder each fail with a message that names what was looked for.
	/// </summary>
	[Fact]
	public void SourceTree_WhenSomethingIsMissing_SaysWhatItLookedFor()
	{
		// Arrange
		string root = Path.GetPathRoot(AppContext.BaseDirectory)!;

		// Act
		DirectoryNotFoundException solution = Assert.Throws<DirectoryNotFoundException>(() => SourceTree.FindRepositoryRoot(root));
		DirectoryNotFoundException key = Assert.Throws<DirectoryNotFoundException>(() => SourceTree.FromAssemblyMetadata(typeof(SourceTreeTests).Assembly, "NoSuchKey"));
		DirectoryNotFoundException folder = Assert.Throws<DirectoryNotFoundException>(() => SourceTree.ProductFiles("src/nettiller/NoSuchFolder"));

		// Assert
		Assert.Contains("dotnet-projects.slnx", solution.Message, StringComparison.Ordinal);
		Assert.Contains("NoSuchKey", key.Message, StringComparison.Ordinal);
		Assert.Contains("NoSuchFolder", folder.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the sources of a folder come without those the build writes.
	/// </summary>
	[Fact]
	public void ProductFiles_SkipsTheBuildOutput()
	{
		// Act
		string[] files = [.. SourceTree.ProductFiles("src/nettiller/Core")];

		// Assert
		Assert.Contains(files, static file => file.EndsWith("NetTillerClient.cs", StringComparison.Ordinal));
		Assert.DoesNotContain(files, static file => file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
	}
}
