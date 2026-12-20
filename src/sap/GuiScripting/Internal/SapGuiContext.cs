// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The collaborators that one <c>Connect()</c> shares with every wrapper it creates.
/// </summary>
/// <remarks>
/// <para>
/// Wrappers are not resolved from dependency injection because they own COM objects and belong to the caller; the connector hands each of them this context instead.
/// </para>
/// </remarks>
internal sealed class SapGuiContext
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiContext"/> class.
	/// </summary>
	/// <param name="dispatcher">The late-bound COM dispatcher.</param>
	/// <param name="options">The effective options.</param>
	/// <param name="timeProvider">The clock.</param>
	/// <param name="logger">The logger.</param>
	internal SapGuiContext(IComDispatcher dispatcher, SapGuiScriptingOptions options, TimeProvider timeProvider, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		Dispatcher = dispatcher;
		Options = options;
		Logger = logger;
		TimeProvider = timeProvider;
		Waiter = new SapGuiWaiter(options, timeProvider, logger);
	}

	/// <summary>Gets the clock.</summary>
	internal TimeProvider TimeProvider { get; }

	/// <summary>Gets the late-bound COM dispatcher.</summary>
	internal IComDispatcher Dispatcher { get; }

	/// <summary>Gets the effective options.</summary>
	internal SapGuiScriptingOptions Options { get; }

	/// <summary>Gets the logger.</summary>
	internal ILogger Logger { get; }

	/// <summary>Gets the waiter.</summary>
	internal SapGuiWaiter Waiter { get; }
}
