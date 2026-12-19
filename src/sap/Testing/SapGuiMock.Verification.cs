// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Sap.GuiScripting.Testing;

public sealed partial class SapGuiMock
{
	private readonly List<SapGuiMockAction> _actions = [];
	private readonly List<SapGuiMockSetup> _setups = [];

	/// <summary>Gets everything that the code under test did, in order.</summary>
	/// <value>The actions.</value>
	public IReadOnlyList<SapGuiMockAction> Actions => _actions;

	/// <summary>Says what happens on an action, on every screen.</summary>
	/// <param name="action">The action, or a pattern without an argument.</param>
	/// <returns>The set-up to add effects to.</returns>
	/// <remarks>
	/// <para>
	/// For behaviour that belongs to one screen, such as what Enter does there, use <see cref="SapGuiMockScreen.Setup"/>.
	/// </para>
	/// </remarks>
	public SapGuiMockSetup Setup(SapGuiMockAction action)
	{
		ArgumentNullException.ThrowIfNull(action);

		SapGuiMockSetup setup = new(action);
		_setups.Add(setup);
		return setup;
	}

	/// <summary>Checks how often an action happened.</summary>
	/// <param name="action">The action, or a pattern without an argument.</param>
	/// <param name="times">The expectation; at least once by default.</param>
	/// <exception cref="SapGuiMockException">Thrown when the count does not meet the expectation; the message lists what did happen.</exception>
	public void Verify(SapGuiMockAction action, SapGuiMockTimes? times = null)
	{
		ArgumentNullException.ThrowIfNull(action);
		times ??= SapGuiMockTimes.AtLeastOnce;

		int count = _actions.Count(action.Matches);
		if (times.Allows(count))
		{
			return;
		}

		StringBuilder message = new();
		message.Append(CultureInfo.InvariantCulture, $"Expected '{action}' {times}, but it happened {count} times. Actions:");
		foreach (SapGuiMockAction actual in _actions)
		{
			message.AppendLine().Append("  ").Append(actual);
		}

		throw new SapGuiMockException(message.ToString());
	}

	internal void Record(SapGuiMockAction action) => _actions.Add(action);

	internal SapGuiMockSetup? FindSetup(SapGuiMockAction action) => _setups.FindLast(setup => setup.Action.Matches(action));
}
