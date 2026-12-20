// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiScriptingConnector"/> over a fake Running Object Table and a fake object graph: the attach flow, the version gate, and the release of the
/// COM objects it acquires.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The tests dispose the application they connect, or assert that Connect disposed nothing it returned.")]
public sealed class SapGuiScriptingConnectorTests
{
	private static FakeComNode NewEngine(int majorVersion) => new FakeComNode("engine").WithValue("MajorVersion", majorVersion);

	private static FakeComNode NewRoot(FakeComNode? engine) => new FakeComNode("rot").WithMethod("GetScriptingEngine", _ => engine);

	private static SapGuiScriptingConnector NewConnector(FakeComDispatcher dispatcher, FakeRotAccessor rot, SapGuiScriptingOptions? options = null) =>
		new(dispatcher, rot, Options.Create(options ?? new SapGuiScriptingOptions()), new SteppingTimeProvider(), NullLoggerFactory.Instance);

	/// <summary>
	/// Verifies that the release is taken from <c>MajorVersion</c>.
	/// </summary>
	/// <param name="majorVersion">The value that SAP GUI reports.</param>
	/// <param name="major">The expected major number.</param>
	/// <param name="minor">The expected minor number.</param>
	[Theory]
	[InlineData(8000, 8, 0)]
	[InlineData(8100, 8, 10)]
	[InlineData(7700, 7, 70)]
	[InlineData(8005, 8, 0)]
	public void MapVersion_DecodesMajorVersion(int majorVersion, int major, int minor) => Assert.Equal(new SapGuiVersion(major, minor), SapGuiScriptingConnector.MapVersion(majorVersion));

	/// <summary>
	/// Verifies that a supported release attaches, that the ROT is asked for <c>SAPGUI</c>, and that the ROT object is released while the engine stays with the application.
	/// </summary>
	/// <param name="majorVersion">The value that SAP GUI reports.</param>
	/// <param name="major">The expected major number.</param>
	/// <param name="minor">The expected minor number.</param>
	[Theory]
	[InlineData(8000, 8, 0)]
	[InlineData(8100, 8, 10)]
	public void Connect_SupportedVersion_ReturnsApplicationAndReleasesTheRotObject(int majorVersion, int major, int minor)
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode engine = NewEngine(majorVersion);
		FakeComNode root = NewRoot(engine);
		FakeRotAccessor rot = new(root);
		SapGuiScriptingConnector connector = NewConnector(dispatcher, rot);

		// Act
		ISapGuiApplication application = connector.Connect();

		// Assert
		Assert.Equal(["SAPGUI"], rot.Requests);
		Assert.Equal(new SapGuiVersion(major, minor), application.Version);
		Assert.NotNull(application.Capabilities);
		Assert.Equal(1, dispatcher.ReleaseCount(root));
		Assert.Equal(0, dispatcher.ReleaseCount(engine));

		// Act
		application.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(engine));
	}

	/// <summary>
	/// Verifies that a release outside the supported range is refused, that the exception says which release and which range, and that the engine is released.
	/// </summary>
	/// <param name="majorVersion">The value that SAP GUI reports.</param>
	[Theory]
	[InlineData(7300)]
	[InlineData(8110)]
	[InlineData(8200)]
	[InlineData(9000)]
	public void Connect_UnsupportedVersion_ThrowsAndReleasesTheEngine(int majorVersion)
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode engine = NewEngine(majorVersion);
		SapGuiScriptingConnector connector = NewConnector(dispatcher, new FakeRotAccessor(NewRoot(engine)));

		// Act
		UnsupportedSapGuiVersionException exception = Assert.Throws<UnsupportedSapGuiVersionException>(connector.Connect);

		// Assert
		Assert.Equal(SapGuiScriptingConnector.MapVersion(majorVersion), exception.Version);
		Assert.Equal(new SapGuiVersionRange(new SapGuiVersion(7, 40), new SapGuiVersion(8, 10)), exception.SupportedVersions);
		Assert.Equal(1, dispatcher.ReleaseCount(engine));
	}

	/// <summary>
	/// Verifies that the older releases that the library supports are accepted by default.
	/// </summary>
	/// <param name="majorVersion">The value that SAP GUI reports.</param>
	[Theory]
	[InlineData(7400)]
	[InlineData(7700)]
	public void Connect_OlderSupportedVersion_Attaches(int majorVersion)
	{
		// Arrange
		SapGuiScriptingConnector connector = NewConnector(new FakeComDispatcher(), new FakeRotAccessor(NewRoot(NewEngine(majorVersion))));

		// Act
		using ISapGuiApplication application = connector.Connect();

		// Assert
		Assert.Equal(SapGuiScriptingConnector.MapVersion(majorVersion), application.Version);
	}

	/// <summary>
	/// Verifies that a range narrowed by the options is the one that the gate applies.
	/// </summary>
	/// <param name="majorVersion">The value that SAP GUI reports.</param>
	/// <param name="accepted">Whether the release is accepted.</param>
	[Theory]
	[InlineData(8000, false)]
	[InlineData(8100, true)]
	public void Connect_NarrowedRange_AppliesTheNarrowedGate(int majorVersion, bool accepted)
	{
		// Arrange
		SapGuiScriptingOptions options = new() { SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 10), new SapGuiVersion(8, 10)) };
		SapGuiScriptingConnector connector = NewConnector(new FakeComDispatcher(), new FakeRotAccessor(NewRoot(NewEngine(majorVersion))), options);

		// Act
		Exception? failure = Record.Exception(() => connector.Connect().Dispose());

		// Assert
		Assert.Equal(options.SupportedVersions, connector.SupportedVersions);
		Assert.Equal(accepted, failure is null);
		Assert.True(accepted || failure is UnsupportedSapGuiVersionException);
	}

	/// <summary>
	/// Verifies that a missing ROT entry is reported as scripting being unavailable.
	/// </summary>
	[Fact]
	public void Connect_SapGuiNotRunning_ThrowsScriptingUnavailable()
	{
		// Arrange
		SapGuiScriptingConnector connector = NewConnector(new FakeComDispatcher(), new FakeRotAccessor(null));

		// Act & Assert
		Assert.Throws<SapGuiScriptingUnavailableException>(connector.Connect);
	}

	/// <summary>
	/// Verifies that a failing <c>GetScriptingEngine</c> is reported as scripting being unavailable, with the cause, and that the ROT object is released.
	/// </summary>
	[Fact]
	public void Connect_EngineCallFails_ThrowsScriptingUnavailableAndReleasesTheRotObject()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		SapGuiException cause = new("no engine");
		FakeComNode root = new FakeComNode("rot").WithMethod("GetScriptingEngine", _ => throw cause);
		SapGuiScriptingConnector connector = NewConnector(dispatcher, new FakeRotAccessor(root));

		// Act
		SapGuiScriptingUnavailableException exception = Assert.Throws<SapGuiScriptingUnavailableException>(connector.Connect);

		// Assert
		Assert.Same(cause, exception.InnerException);
		Assert.Equal(1, dispatcher.ReleaseCount(root));
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> engine is reported as scripting being unavailable.
	/// </summary>
	[Fact]
	public void Connect_EngineIsNull_ThrowsScriptingUnavailableAndReleasesTheRotObject()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode root = NewRoot(null);
		SapGuiScriptingConnector connector = NewConnector(dispatcher, new FakeRotAccessor(root));

		// Act & Assert
		Assert.Throws<SapGuiScriptingUnavailableException>(connector.Connect);
		Assert.Equal(1, dispatcher.ReleaseCount(root));
	}

	/// <summary>
	/// Verifies that two connects are independent: disposing one application releases only its own engine.
	/// </summary>
	[Fact]
	public void Connect_CalledTwice_ReturnsIndependentApplications()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode first = NewEngine(8100);
		FakeComNode second = NewEngine(8100);
		Queue<FakeComNode> engines = new([first, second]);
		FakeComNode root = new FakeComNode("rot").WithMethod("GetScriptingEngine", _ => engines.Dequeue());
		SapGuiScriptingConnector connector = NewConnector(dispatcher, new FakeRotAccessor(root));
		ISapGuiApplication one = connector.Connect();
		ISapGuiApplication two = connector.Connect();

		// Act
		one.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(first));
		Assert.Equal(0, dispatcher.ReleaseCount(second));

		// Act
		two.Dispose();
		two.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(second));
	}

	/// <summary>
	/// Verifies the constructor checks.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_Throw()
	{
		// Arrange
		IOptions<SapGuiScriptingOptions> options = Options.Create(new SapGuiScriptingOptions());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new SapGuiScriptingConnector(null!, new FakeRotAccessor(null), options));
		Assert.Throws<ArgumentNullException>(() => new SapGuiScriptingConnector(new FakeComDispatcher(), null!, options));
		Assert.Throws<ArgumentNullException>(() => new SapGuiScriptingConnector(new FakeComDispatcher(), new FakeRotAccessor(null), null!));
	}

	/// <summary>
	/// Verifies that connecting keeps trying until the connect timeout elapses, and fails at once without one.
	/// </summary>
	/// <param name="timeoutMilliseconds">The connect timeout.</param>
	/// <param name="attempts">How often the Running Object Table is asked.</param>
	[Theory]
	[InlineData(0, 1)]
	[InlineData(1000, 6)]
	public void Connect_SapLogonNotRunning_RetriesUntilTheConnectTimeout(int timeoutMilliseconds, int attempts)
	{
		// Arrange
		FakeRotAccessor rot = new(null);
		SapGuiScriptingConnector connector = NewConnector(new FakeComDispatcher(), rot, new SapGuiScriptingOptions { ConnectTimeout = TimeSpan.FromMilliseconds(timeoutMilliseconds) });

		// Act & Assert
		Assert.Throws<SapGuiScriptingUnavailableException>(connector.Connect);
		Assert.Equal(attempts, rot.Requests.Count);
	}
}
