// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers applying one fault to a tree.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FaultInjectorTests : IDisposable
{
	private readonly string _tree = Directory.CreateTempSubdirectory("evaluation").FullName;

	public void Dispose() => Directory.Delete(_tree, recursive: true);

	[Fact]
	public void Apply_ShouldReplaceTheTextAndRestoreShouldGiveTheBytesBack()
	{
		string path = Path.Combine(_tree, "A.cs");
		byte[] original = [0xEF, 0xBB, 0xBF, .. "a < b;\r\nkeep;\r\n"u8];
		File.WriteAllBytes(path, original);

		byte[] saved = FaultInjector.Apply(_tree, new Fault { Id = "f", File = "A.cs", Text = "a < b", Replacement = "a > b" });

		byte[] expected = [0xEF, 0xBB, 0xBF, .. "a > b;\r\nkeep;\r\n"u8];
		Assert.Equal(expected, File.ReadAllBytes(path));
		Assert.Equal(original, saved);
	}

	[Theory]
	[InlineData("missing")]
	[InlineData("twice")]
	[InlineData("")]
	public void Apply_ShouldRefuseATextNotFoundExactlyOnce(string text)
	{
		File.WriteAllText(Path.Combine(_tree, "A.cs"), "twice twice");

		Assert.Throws<InvalidDataException>(
			() => FaultInjector.Apply(_tree, new Fault { Id = "f", File = "A.cs", Text = text, Replacement = "x" }));
		Assert.Equal("twice twice", File.ReadAllText(Path.Combine(_tree, "A.cs")));
	}

	[Theory]
	[InlineData("../outside.cs")]
	[InlineData("Gone.cs")]
	public void Apply_ShouldRefuseAFileThatIsNotInTheTree(string file)
	{
		Assert.Throws<InvalidDataException>(
			() => FaultInjector.Apply(_tree, new Fault { Id = "f", File = file, Text = "a", Replacement = "b" }));
	}
}
