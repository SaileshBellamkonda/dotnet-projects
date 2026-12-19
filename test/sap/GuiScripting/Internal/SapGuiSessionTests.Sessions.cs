// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that a new session is the child that was not there before, and that the session waits until it is ready.
	/// </summary>
	[Fact]
	public void CreateSession_ReturnsTheNewChildOfTheConnection()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode created = new FakeComNode("new").WithValue("Id", "/app/con[0]/ses[1]").WithGetter("Busy", _ => false);
		List<FakeComNode> children = [harness.Node];
		FakeComNode connection = new FakeComNode("con").WithGetter("Children", _ => FakeComNode.Collection([.. children]));
		harness.Node
			.WithValue("Parent", connection)
			.WithMethod(
				"CreateSession",
				_ =>
				{
					children.Add(created);
					return null;
				});

		// Act
		using ISapGuiSession session = harness.Session.CreateSession();

		// Assert
		Assert.Equal("/app/con[0]/ses[1]", session.Id);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(connection));
	}

	/// <summary>
	/// Verifies that a session that does not appear raises a timeout.
	/// </summary>
	[Fact]
	public void CreateSession_SessionNeverAppears_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode connection = new FakeComNode("con").WithGetter("Children", _ => FakeComNode.Collection([harness.Node]));
		harness.Node.WithValue("Parent", connection).WithMethod("CreateSession", _ => null);

		// Act & Assert
		Assert.Throws<SapGuiTimeoutException>(() => harness.Session.CreateSession(TimeSpan.FromSeconds(1)));
	}
}
