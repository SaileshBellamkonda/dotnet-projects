// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A message body leaves no copy of what it held.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BodyWriterTests
{
	[Fact]
	[Trait("Case", "TC-SEPARATION-116")]
	public void BufferThatGrows_IsErasedBehind()
	{
		SshMonitorBodyWriter writer = new();
		Memory<byte> first = writer.GetMemory(16);
		first.Span[..16].Fill(0x5a);
		writer.Advance(16);

		Memory<byte> larger = writer.GetMemory(4096);

		Assert.True(first.Span.IndexOfAnyExcept((byte)0) < 0);
		Assert.Equal(16, writer.WrittenCount);
		Assert.True(writer.WrittenSpan.IndexOfAnyExcept((byte)0x5a) < 0);
		Assert.True(larger.Length >= 4096);
	}
}
