// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that a component is found by ID and wrapped in the typed interface that its type maps to.
	/// </summary>
	[Fact]
	public void FindById_ExistingComponent_ReturnsTheTypedWrapper()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/usr/txtA", NewTextField("wnd[0]/usr/txtA"));

		// Act
		ISapGuiTextField field = harness.Session.FindById<ISapGuiTextField>("wnd[0]/usr/txtA");
		field.Text = "hello";

		// Assert
		Assert.Equal("wnd[0]/usr/txtA", field.Id);
		Assert.Equal("hello", field.Text);
		Assert.Equal(SapGuiComponentType.TextField, field.ComponentType);
	}

	/// <summary>
	/// Verifies that an ID that does not exist raises a not-found exception that names the ID.
	/// </summary>
	[Fact]
	public void FindById_MissingComponent_ThrowsNotFound()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiComponentNotFoundException exception = Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindById("wnd[0]/usr/nothing"));

		// Assert
		Assert.Equal("wnd[0]/usr/nothing", exception.ComponentId);
	}

	/// <summary>
	/// Verifies that a component of another type raises a mismatch exception that carries both types and that the component is released at once.
	/// </summary>
	[Fact]
	public void FindById_WrongType_ThrowsTypeMismatchAndReleasesTheComponent()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode button = harness.Add("wnd[0]/tbar[1]/btn[8]", FakeComNode.Component("wnd[0]/tbar[1]/btn[8]", SapGuiComponentType.Button));

		// Act
		SapGuiComponentTypeMismatchException exception = Assert.Throws<SapGuiComponentTypeMismatchException>(() => harness.Session.FindById<ISapGuiTextField>("wnd[0]/tbar[1]/btn[8]"));

		// Assert
		Assert.Equal("wnd[0]/tbar[1]/btn[8]", exception.ComponentId);
		Assert.Equal(typeof(ISapGuiTextField), exception.ExpectedType);
		Assert.Equal(SapGuiComponentType.Button, exception.ActualType);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(button));
	}

	/// <summary>
	/// Verifies that <c>TryFindById</c> reports a match, a missing component and a wrong type without throwing.
	/// </summary>
	[Fact]
	public void TryFindById_ReportsMatchMissingAndWrongType()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("txt", NewTextField("txt"));
		FakeComNode button = harness.Add("btn", FakeComNode.Component("btn", SapGuiComponentType.Button));

		// Act
		bool found = harness.Session.TryFindById("txt", out ISapGuiTextField? field);
		bool missing = harness.Session.TryFindById("none", out ISapGuiTextField? none);
		bool wrong = harness.Session.TryFindById("btn", out ISapGuiTextField? mismatch);

		// Assert
		Assert.True(found);
		Assert.NotNull(field);
		Assert.False(missing);
		Assert.Null(none);
		Assert.False(wrong);
		Assert.Null(mismatch);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(button));
	}

	/// <summary>
	/// Verifies that waiting for a component polls until it exists.
	/// </summary>
	[Fact]
	public void WaitForComponent_ComponentAppearsLater_ReturnsIt()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode field = NewTextField("late");
		int lookups = 0;
		harness.Node.WithMethod("FindById", _ => ++lookups > 3 ? field : null);

		// Act
		ISapGuiTextField result = harness.Session.WaitForComponent<ISapGuiTextField>("late", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("late", result.Id);
		Assert.Equal(4, lookups);
		Assert.Equal(3, harness.Time.Delays.Count);
	}

	/// <summary>
	/// Verifies that waiting for a component that never appears raises a timeout that names it.
	/// </summary>
	[Fact]
	public void WaitForComponent_ComponentNeverAppears_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiTimeoutException exception = Assert.Throws<SapGuiTimeoutException>(() => harness.Session.WaitForComponent<ISapGuiTextField>("never", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("never", exception.Condition, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that waiting for a component to disappear polls until it is gone, and that the components it saw are released.
	/// </summary>
	[Fact]
	public void WaitUntilGone_ComponentDisappears_ReturnsAndReleasesWhatItSaw()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode popup = FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow);
		int lookups = 0;
		harness.Node.WithMethod("FindById", _ => ++lookups <= 2 ? popup : null);

		// Act
		harness.Session.WaitUntilGone("wnd[1]", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, harness.Dispatcher.ReleaseCount(popup));
		Assert.Equal(2, harness.Time.Delays.Count);
	}

	/// <summary>
	/// Verifies that waiting for a component that never disappears raises a timeout.
	/// </summary>
	[Fact]
	public void WaitUntilGone_ComponentStays_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[1]", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow));

		// Act & Assert
		Assert.Throws<SapGuiTimeoutException>(() => harness.Session.WaitUntilGone("wnd[1]", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that each wait of the session ends with a cancellation when its token is cancelled.
	/// </summary>
	[Fact]
	public void Waits_TokenCancelled_ThrowCancellation()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[1]", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow));
		harness.BusyFor(int.MaxValue);
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitReady(cancellationToken: cancellation.Token));
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitForComponent<ISapGuiTextField>("never", cancellationToken: cancellation.Token));
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitUntilGone("wnd[1]", cancellationToken: cancellation.Token));
	}

	/// <summary>
	/// Verifies that the tracked component objects are released once by <c>ReleaseComponents</c> and not again on disposal.
	/// </summary>
	[Fact]
	public void ReleaseComponents_ReleasesEachTrackedObjectOnce()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode first = harness.Add("a", NewTextField("a"));
		FakeComNode second = harness.Add("b", NewTextField("b"));
		harness.Session.FindById("a");
		harness.Session.FindById("b");

		// Act
		harness.Session.ReleaseComponents();
		harness.Session.ReleaseComponents();
		harness.Session.Dispose();

		// Assert
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(first));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(second));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(harness.Node));
	}

	/// <summary>
	/// Verifies that disposal releases the tracked components and the session object, once, however often it is called, and that later use is refused.
	/// </summary>
	[Fact]
	public void Dispose_ReleasesTrackedComponentsAndTheSessionOnce()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode field = harness.Add("a", NewTextField("a"));
		harness.Session.FindById("a");

		// Act
		harness.Session.Dispose();
		harness.Session.Dispose();

		// Assert
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(field));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(harness.Node));
		Assert.Throws<ObjectDisposedException>(() => harness.Session.StartTransaction("VA01"));
		Assert.Throws<ObjectDisposedException>(() => harness.Session.FindById("a"));
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public void Members_InvalidArguments_Throw()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act & Assert
		Assert.Throws<ArgumentException>(() => harness.Session.StartTransaction(" "));
		Assert.Throws<ArgumentException>(() => harness.Session.SendCommand(string.Empty));
		Assert.Throws<ArgumentException>(() => harness.Session.FindById(" "));
		Assert.Throws<ArgumentNullException>(() => harness.Session.Logon(null!));
	}
}
