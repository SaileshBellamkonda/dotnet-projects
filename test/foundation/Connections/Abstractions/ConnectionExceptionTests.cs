// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionExceptionTests
{
	[Fact]
	public void Message_WithoutAStatus_HoldsTheNameAndTheReason()
	{
		ConnectionException exception = new("crm", ConnectionFailureReason.Timeout);

		Assert.Equal("Connection 'crm' failed: Timeout.", exception.Message);
		Assert.Equal("crm", exception.ConnectionName);
		Assert.Equal(ConnectionFailureReason.Timeout, exception.Reason);
		Assert.Null(exception.StatusCode);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public void Message_WithAStatus_HoldsItToo()
	{
		ConnectionException exception = new("crm", ConnectionFailureReason.Rejected) { StatusCode = 409 };

		Assert.Equal("Connection 'crm' failed: Rejected, status 409.", exception.Message);
		Assert.Equal(409, exception.StatusCode);
	}

	// A step can be given any text as a connection name, a pasted secret included, so only a text that can be a name is kept.
	[Theory]
	[InlineData("")]
	[InlineData("marker secret")]
	[InlineData("marker\r\nforged")]
	[InlineData("secret:env:marker")]
	[InlineData("marker-8901234567890123456789012345678901234567890123456789012345")]
	public void Constructor_TextThatIsNoName_IsNotKept(string text)
	{
		ConnectionException exception = new(text, ConnectionFailureReason.UnknownConnection);

		Assert.Equal("(invalid name)", exception.ConnectionName);
		Assert.Equal("Connection '(invalid name)' failed: UnknownConnection.", exception.Message);
		Assert.DoesNotContain("marker", exception.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void Constructor_WithoutAName_Throws() => Assert.Throws<ArgumentNullException>(() => new ConnectionException(null!, ConnectionFailureReason.None));
}
