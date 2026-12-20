// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// A <see cref="SapGuiSession"/> over a fake object graph, with a fake clock, for the tests of the session, the component wrappers and the waiting helpers.
/// </summary>
/// <remarks>
/// <para>
/// <c>FindById</c> on the session node answers from <see cref="Components"/> and returns <see langword="null"/> for an ID that is not registered, as SAP GUI does when
/// the second argument is <see langword="false"/>.
/// </para>
/// </remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the session and disposes it.")]
internal sealed class FakeSessionHarness : IDisposable
{
	private int _busyPolls;

	/// <summary>
	/// Initializes a new instance of the <see cref="FakeSessionHarness"/> class.
	/// </summary>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <param name="logger">The logger, or <see langword="null"/> for none.</param>
	internal FakeSessionHarness(SapGuiScriptingOptions? options = null, ILogger? logger = null)
	{
		Options = options ?? new SapGuiScriptingOptions();
		Dispatcher = new FakeComDispatcher();
		Time = new SteppingTimeProvider();
		Node = new FakeComNode("session")
			.WithValue("Id", "/app/con[0]/ses[0]")
			.WithValue("ActiveWindow", FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow))
			.WithGetter("Busy", _ => _busyPolls-- > 0)
			.WithMethod("FindById", args => Components.GetValueOrDefault((string)args[0]!));
		Context = new SapGuiContext(Dispatcher, Options, Time, logger ?? NullLogger.Instance);
		Session = new SapGuiSession(Context, Node, owner: null);
	}

	/// <summary>Gets the options.</summary>
	internal SapGuiScriptingOptions Options { get; }

	/// <summary>Gets the dispatcher that records calls and releases.</summary>
	internal FakeComDispatcher Dispatcher { get; }

	/// <summary>Gets the fake clock.</summary>
	internal SteppingTimeProvider Time { get; }

	/// <summary>Gets the session COM object.</summary>
	internal FakeComNode Node { get; }

	/// <summary>Gets the shared context.</summary>
	internal SapGuiContext Context { get; }

	/// <summary>Gets the session under test.</summary>
	internal SapGuiSession Session { get; }

	/// <summary>Gets the components that <c>FindById</c> resolves, by ID.</summary>
	internal Dictionary<string, FakeComNode> Components { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Registers a component.
	/// </summary>
	/// <param name="id">The ID that <c>FindById</c> resolves.</param>
	/// <param name="node">The component.</param>
	/// <returns>The component.</returns>
	internal FakeComNode Add(string id, FakeComNode node)
	{
		Components[id] = node;
		return node;
	}

	/// <summary>
	/// Makes the session report itself busy for a number of polls.
	/// </summary>
	/// <param name="polls">How many reads of <c>Busy</c> return <see langword="true"/>.</param>
	internal void BusyFor(int polls) => _busyPolls = polls;

	/// <inheritdoc />
	public void Dispose() => Session.Dispose();
}
