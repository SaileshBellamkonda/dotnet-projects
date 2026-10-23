// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The row of the transfer tests of the client that checks the hazard behind the rule for the content of an upload. The transfer through the client is covered by <c>ClientFileTransferTests</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientTransferTests
{
	/// <summary>
	/// Pins the hazard behind the producer rule: converting a null array to the nullable content yields a present, empty content,
	/// not an absent one, so it would pass validation as an empty upload.
	/// </summary>
	[Fact]
	public void Content_FromANullArray_IsPresentAndEmptyNotAbsent()
	{
		// Arrange
		byte[]? absent = null;

		// Act
		ReadOnlyMemory<byte>? converted = absent;

		// Assert
		Assert.True(converted.HasValue);
		Assert.True(converted.Value.IsEmpty);
		Assert.Null(new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "/x" }.Content);
	}
}
