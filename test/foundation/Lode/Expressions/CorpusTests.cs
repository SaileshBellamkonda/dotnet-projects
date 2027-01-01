// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Runs the vectors of the conformance corpus at the level of expressions through the evaluator.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CorpusTests
{
	/// <summary>Gets the names of the vectors.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Vectors => [.. ExpressionVector.Names()];

	/// <summary>A vector gives its expected data byte for byte, or exactly its diagnostics.</summary>
	/// <param name="name">The name of the vector.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[MemberData(nameof(Vectors))]
	public async Task EvaluateAsync_ShouldGiveTheDataOrTheDiagnosticsOfAVector(string name)
	{
		// Arrange
		ExpressionVector vector = ExpressionVector.Load(name);

		// Act
		LodeReadResult result = await LodeEvaluator.EvaluateAsync(vector.Input, vector.Options(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(vector.Diagnostics(), [.. result.Diagnostics.Select(d => (d.Code, d.Line, d.Column, d.Source))]);
		Assert.Equal(vector.Expected, result.Document is null ? null : Compact(result.Document));
	}

	private static string Compact(LodeNode document)
	{
		ArrayBufferWriter<byte> output = new();
		Assert.True(new CompactWriter(output, sorted: false).TryWrite(document, out _));
		return Encoding.UTF8.GetString(output.WrittenSpan);
	}
}
