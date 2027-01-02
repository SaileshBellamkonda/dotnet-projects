// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="DeclarationSurface"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeclarationSurfaceTests
{
	private const string SOURCE = "class A { public const int Limit = 1; public int Twice(int x) => x * 2; public int P { get { return 1; } } }";

	[Theory]
	[InlineData("x * 2", "x + x")]
	[InlineData("return 1;", "return 2;")]
	[InlineData("class A", "/* note */ class A")]
	public void Hash_ChangeInsideABodyOrAComment_IsTheSame(string from, string to)
		=> Assert.Equal(DeclarationSurface.Hash(SOURCE), DeclarationSurface.Hash(SOURCE.Replace(from, to, StringComparison.Ordinal)));

	[Theory]
	[InlineData("Limit = 1", "Limit = 2")]
	[InlineData("int x)", "long x)")]
	[InlineData("class A", "[System.Obsolete] class A")]
	[InlineData("public int P", "public int Twice(long x) => 0; public int P")]
	public void Hash_ChangeOfADeclaration_Differs(string from, string to)
		=> Assert.NotEqual(DeclarationSurface.Hash(SOURCE), DeclarationSurface.Hash(SOURCE.Replace(from, to, StringComparison.Ordinal)));

	[Theory]
	[InlineData("class A {")]
	[InlineData("#if DEBUG\nclass A { }\n#endif")]
	[InlineData("[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] class A { }")]
	public void Hash_SourceThatCannotBeNarrowed_IsNull(string source)
		=> Assert.Null(DeclarationSurface.Hash(source));
}
